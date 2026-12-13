#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UMA;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.Tests
{
    public sealed class UMABlendShapeDynamicExpressionsTests
    {
        private const string UMA3GroupPath =
            "Assets/UMA/UMA3/Races/Expressions/DynamicExpressionSet/" +
            "UMA 30 Expression Set_ExpressionGroup.asset";

        private readonly List<UnityEngine.Object> _objects =
            new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _objects.Count - 1; i >= 0; i--)
                if (_objects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_objects[i]);
            _objects.Clear();
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void SamplesHaveExpectedShapesAndOnlyUMA3ExpressionIds()
        {
            UMAExpressionGroup group =
                AssetDatabase.LoadAssetAtPath<UMAExpressionGroup>(UMA3GroupPath);
            if (group == null)
                Assert.Ignore("UMA 3 expression group not installed: " + UMA3GroupPath);

            Assert.AreEqual(67, Shapes(UMABlendShapeExpressionPreset.VRKit).Count);
            Assert.AreEqual(53, Shapes(UMABlendShapeExpressionPreset.Legacy).Count);
            Assert.AreEqual(17, Shapes(UMABlendShapeExpressionPreset.Salsa).Count);
            Assert.AreEqual(0, Shapes(UMABlendShapeExpressionPreset.Custom).Count);

            foreach (UMABlendShapeExpressionPreset preset in
                UMABlendShapeExpressionPresets.All)
            {
                HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
                foreach (UMAEmulatedBlendShape shape in Shapes(preset))
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(shape.blendShapeName));
                    Assert.IsTrue(names.Add(shape.blendShapeName),
                        preset + " repeats " + shape.blendShapeName);
                    Assert.Greater(shape.expressions.Count, 0, shape.blendShapeName);
                    foreach (UMABlendShapeExpressionDriver driver in shape.expressions)
                    {
                        Assert.IsTrue(group.TryGetDefinition(driver.expression,
                                out UMAExpressionDefinition definition),
                            preset + "/" + shape.blendShapeName + " plays unknown " +
                            driver.expression);
                        // Min is the expression's rest value, so an idle shape
                        // never moves the face.
                        Assert.AreEqual(definition.DefaultValue, driver.min, 0.0001f,
                            preset + "/" + shape.blendShapeName + " " +
                            driver.expression);
                    }
                }
            }

            List<UMAEmulatedBlendShape> vrkit = Shapes(UMABlendShapeExpressionPreset.VRKit);
            for (int i = 0; i < UMABlendShapeExpressionPresets.ARKitNames.Length; i++)
                Assert.AreEqual(UMABlendShapeExpressionPresets.ARKitNames[i],
                    vrkit[i].blendShapeName);
            foreach (UMAEmulatedBlendShape shape in
                Shapes(UMABlendShapeExpressionPreset.Legacy))
                StringAssert.StartsWith(UMABlendShapeExpressionPresets.LegacyPrefix,
                    shape.blendShapeName);
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void LoadedSampleIsAnEditableCopy()
        {
            UMABlendShapeDynamicExpressions component = NewRig(out _, out _,
                Definition("jawOpen_Close", 0.5f));
            component.LoadPreset(UMABlendShapeExpressionPreset.Legacy);
            Assert.AreEqual(UMABlendShapeExpressionPreset.Legacy, component.preset);
            component.blendShapes[0].blendShapeName = "Edited";
            component.blendShapes[0].expressions[0].max = 0.1f;

            List<UMAEmulatedBlendShape> fresh =
                Shapes(UMABlendShapeExpressionPreset.Legacy);
            Assert.AreEqual("UMA Player Eyes Left", fresh[0].blendShapeName);
            Assert.AreEqual(0f, fresh[0].expressions[0].max, 0.0001f);

            component.LoadPreset(UMABlendShapeExpressionPreset.Custom);
            Assert.AreEqual(0, component.blendShapes.Count);
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void BlendShapeWeightPlaysExpressionAndReleasesAtNeutral()
        {
            UMABlendShapeDynamicExpressions component = NewRig(
                out DynamicExpressionPlayer player, out SkinnedMeshRenderer renderer,
                Definition("jawOpen_Close", 0.5f), Definition("viseme_aa", 0f));
            component.blendShapes = new List<UMAEmulatedBlendShape>
            {
                new UMAEmulatedBlendShape("jawOpen",
                    new UMABlendShapeExpressionDriver("jawOpen_Close", 0.5f, 1f)),
                new UMAEmulatedBlendShape("viseme_aa",
                    new UMABlendShapeExpressionDriver("viseme_aa", 0f, 1f)),
            };
            component.MarkDirty();
            int added = 0;
            component.BlendShapesAdded.AddListener(r => added++);

            component.Apply();
            Mesh mesh = renderer.sharedMesh;
            Assert.AreEqual(1, added);
            Assert.GreaterOrEqual(mesh.GetBlendShapeIndex("jawOpen"), 0);
            Assert.GreaterOrEqual(mesh.GetBlendShapeIndex("viseme_aa"), 0);
            Assert.AreEqual(Vector3.zero, FrameDelta(mesh, "jawOpen"));
            AssertReleased(player, "jawOpen_Close", 0.5f);
            AssertReleased(player, "viseme_aa", 0f);

            SetWeight(renderer, "jawOpen", 50f);
            SetWeight(renderer, "viseme_aa", 100f);
            component.Apply();
            AssertDriven(player, "jawOpen_Close", 0.75f);
            AssertDriven(player, "viseme_aa", 1f);

            SetWeight(renderer, "jawOpen", 0f);
            SetWeight(renderer, "viseme_aa", 0f);
            component.Apply();
            AssertReleased(player, "jawOpen_Close", 0.5f);
            AssertReleased(player, "viseme_aa", 0f);

            component.releaseNeutralExpressions = false;
            component.Apply();
            AssertDriven(player, "jawOpen_Close", 0.5f);
            Assert.AreEqual(1, added);
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void LegacySampleMatchesOldSignedMapping()
        {
            UMABlendShapeDynamicExpressions component = NewRig(
                out DynamicExpressionPlayer player, out SkinnedMeshRenderer renderer,
                Definition("leftEyeIn_Out", 0.5f), Definition("rightEyeIn_Out", 0.5f),
                Definition("leftEyeOpen_Close", 0.5f),
                Definition("mouthNarrow_Pucker", 0.5f));
            component.LoadPreset(UMABlendShapeExpressionPreset.Legacy);
            component.Apply();

            // Old: leftEyeIn_Out = (Right - Left) / 100, rightEyeIn_Out = (Left -
            // Right) / 100, stored as value * 0.5 + 0.5.
            SetWeight(renderer, "UMA Player Eyes Left", 100f);
            SetWeight(renderer, "UMA Player Eyes Right", 30f);
            // Old: leftEyeOpen_Close = -eyelid / 100.
            SetWeight(renderer, "UMA Player Left Eyelid", 40f);
            // Old: mouthNarrow_Pucker = (Pucker - Narrow) / 100.
            SetWeight(renderer, "UMA Player Mouth Narrow", 20f);
            SetWeight(renderer, "UMA Player Mouth Pucker", 80f);
            component.Apply();

            AssertDriven(player, "leftEyeIn_Out", Legacy((30f - 100f) / 100f));
            AssertDriven(player, "rightEyeIn_Out", Legacy((100f - 30f) / 100f));
            AssertDriven(player, "leftEyeOpen_Close", Legacy(-40f / 100f));
            AssertDriven(player, "mouthNarrow_Pucker", Legacy((80f - 20f) / 100f));

            // Equal opposite weights cancel and hand the channel back.
            SetWeight(renderer, "UMA Player Eyes Right", 100f);
            component.Apply();
            AssertReleased(player, "leftEyeIn_Out", 0.5f);

            Assert.That(component.UnresolvedExpressions, Does.Contain("jawOpen_Close"));
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void NewMeshGetsBlendShapesAgainAndKeepsRealShapes()
        {
            UMABlendShapeDynamicExpressions component = NewRig(
                out DynamicExpressionPlayer player, out SkinnedMeshRenderer renderer,
                Definition("jawOpen_Close", 0.5f));
            component.blendShapes = new List<UMAEmulatedBlendShape>
            {
                new UMAEmulatedBlendShape("jawOpen",
                    new UMABlendShapeExpressionDriver("jawOpen_Close", 0.5f, 1f)),
            };
            component.MarkDirty();
            int added = 0;
            component.BlendShapesAdded.AddListener(r => added++);
            component.Apply();
            Assert.AreEqual(1, added);

            // A character rebuild assigns a new mesh. This one already has a real
            // "jawOpen" shape, which is used rather than duplicated.
            Mesh rebuilt = NewMesh("Rebuilt");
            Vector3[] deltas = new Vector3[rebuilt.vertexCount];
            deltas[0] = Vector3.up;
            rebuilt.AddBlendShapeFrame("jawOpen", 100f, deltas, null, null);
            renderer.sharedMesh = rebuilt;
            component.Apply();
            Assert.AreEqual(1, rebuilt.blendShapeCount);
            Assert.AreEqual(1, added);
            Assert.That(component.PreexistingBlendShapes, Does.Contain("jawOpen"));

            SetWeight(renderer, "jawOpen", 100f);
            component.Apply();
            AssertDriven(player, "jawOpen_Close", 1f);

            Mesh empty = NewMesh("Empty");
            renderer.sharedMesh = empty;
            component.Apply();
            Assert.AreEqual(2, added);
            Assert.AreEqual(0, empty.GetBlendShapeIndex("jawOpen"));
            Assert.AreEqual(0, component.PreexistingBlendShapes.Count);
            SetWeight(renderer, "jawOpen", 0f);
            component.Apply();
            AssertReleased(player, "jawOpen_Close", 0.5f);
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void SourceLaneChangeAndDisableReleaseDrivenValues()
        {
            UMABlendShapeDynamicExpressions component = NewRig(
                out DynamicExpressionPlayer player, out SkinnedMeshRenderer renderer,
                Definition("jawOpen_Close", 0.5f));
            component.blendShapes = new List<UMAEmulatedBlendShape>
            {
                new UMAEmulatedBlendShape("jawOpen",
                    new UMABlendShapeExpressionDriver("jawOpen_Close", 0.5f, 1f)),
            };
            component.MarkDirty();
            component.Apply();
            SetWeight(renderer, "jawOpen", 100f);
            component.Apply();
            AssertDriven(player, "jawOpen_Close", 1f);

            component.source = ExpressionSource.Manual;
            component.Apply();
            Assert.IsTrue(player.TryGetExpressionIndex("jawOpen_Close", out int index));
            player.TryGetSourceValue(index, ExpressionSource.Animation, out _,
                out bool animationActive);
            player.TryGetSourceValue(index, ExpressionSource.Manual,
                out float manual, out bool manualActive);
            Assert.IsFalse(animationActive);
            Assert.IsTrue(manualActive);
            Assert.AreEqual(1f, manual, 0.0001f);

            // Edit mode does not call OnDisable on a runtime component.
            typeof(UMABlendShapeDynamicExpressions).GetMethod("OnDisable",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(component, null);
            player.TryGetSourceValue(index, ExpressionSource.Manual, out _,
                out manualActive);
            Assert.IsFalse(manualActive);
        }

        private static float Legacy(float signed) => signed * 0.5f + 0.5f;

        private static List<UMAEmulatedBlendShape> Shapes(
            UMABlendShapeExpressionPreset preset) =>
            UMABlendShapeExpressionPresets.Create(preset);

        private static void SetWeight(SkinnedMeshRenderer renderer, string shape,
            float weight)
        {
            int index = renderer.sharedMesh.GetBlendShapeIndex(shape);
            Assert.GreaterOrEqual(index, 0, shape);
            renderer.SetBlendShapeWeight(index, weight);
        }

        private static Vector3 FrameDelta(Mesh mesh, string shape)
        {
            Vector3[] deltas = new Vector3[mesh.vertexCount];
            mesh.GetBlendShapeFrameVertices(mesh.GetBlendShapeIndex(shape), 0,
                deltas, new Vector3[mesh.vertexCount],
                new Vector3[mesh.vertexCount]);
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < deltas.Length; i++) sum += deltas[i];
            return sum;
        }

        private static void AssertDriven(DynamicExpressionPlayer player, string id,
            float expected)
        {
            Assert.IsTrue(player.TryGetExpressionIndex(id, out int index), id);
            player.TryGetSourceValue(index, ExpressionSource.Animation,
                out float value, out bool active);
            Assert.IsTrue(active, id + " should be driven");
            Assert.AreEqual(expected, value, 0.0001f, id);
            player.TryGetExpression(index, out float effective);
            Assert.AreEqual(expected, effective, 0.0001f, id);
        }

        private static void AssertReleased(DynamicExpressionPlayer player, string id,
            float neutral)
        {
            Assert.IsTrue(player.TryGetExpressionIndex(id, out int index), id);
            player.TryGetSourceValue(index, ExpressionSource.Animation, out _,
                out bool active);
            Assert.IsFalse(active, id + " should be released");
            player.TryGetExpression(index, out float effective);
            Assert.AreEqual(neutral, effective, 0.0001f, id);
        }

        private UMABlendShapeDynamicExpressions NewRig(
            out DynamicExpressionPlayer player, out SkinnedMeshRenderer renderer,
            params (string id, float rest)[] definitions)
        {
            UMAExpressionGroup group =
                Track(ScriptableObject.CreateInstance<UMAExpressionGroup>());
            foreach ((string id, float rest) in definitions)
            {
                DNA dna = Track(ScriptableObject.CreateInstance<DNA>());
                dna.name = id;
                dna.displayName = id;
                dna.defaultValue = rest;
                group.expressions.Add(new UMAExpressionDefinition
                {
                    id = id,
                    displayName = id,
                    dna = dna
                });
            }

            GameObject avatar = Track(new GameObject("BlendShapeExpressionAvatar"));
            avatar.AddComponent<UMAData>();
            player = avatar.AddComponent<DynamicExpressionPlayer>();
            player.expressionGroupOverride = group;
            player.EnableBlinking = false;
            player.EnableSaccades = false;
            player.EnableLookAt = false;
            player.EnableNaturalHeadMotion = false;
            player.processDistance = 0f;
            player.Rebind();

            GameObject rendererObject = new GameObject("UMARenderer");
            rendererObject.transform.SetParent(avatar.transform, false);
            renderer = rendererObject.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = NewMesh("Combined");
            UMABlendShapeDynamicExpressions component =
                rendererObject.AddComponent<UMABlendShapeDynamicExpressions>();
            component.updateMode = UMABlendShapeDynamicExpressions.UpdateMode.Manual;
            return component;
        }

        private static (string, float) Definition(string id, float rest) =>
            (id, rest);

        private Mesh NewMesh(string name)
        {
            Mesh mesh = Track(new Mesh { name = name });
            mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
            mesh.triangles = new[] { 0, 1, 2 };
            return mesh;
        }

        private T Track<T>(T value) where T : UnityEngine.Object
        {
            _objects.Add(value);
            return value;
        }
    }
}
#endif
