#if UNITY_INCLUDE_TESTS
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UMA.HairCards.Editor.Tests
{
    // Mirror for the sculpt brushes: each dab also acts across the groom's symmetry plane.
    // Drives the stage's brush methods directly on an in-memory stage; no Stage window is opened.
    public sealed class HairBrushMirrorTests
    {
        private Mesh sourceMesh;
        private HairCardProfileAsset profile;
        private HairGroomAsset groom;
        private HairCardStage stage;
        private HairSculptLayer layer;
        private bool preferencesWereSuspended;

        [SetUp]
        public void SetUp()
        {
            preferencesWereSuspended = HairEditorPreferences.Suspended;
            HairEditorPreferences.Suspended = true;
            sourceMesh = new Mesh { name = "Mirror Test Scalp" };
            sourceMesh.vertices = new[] { new Vector3(-1f, 0f, -0.5f), new Vector3(1f, 0f, -0.5f), new Vector3(0f, 0f, 0.5f) };
            sourceMesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up };
            sourceMesh.triangles = new[] { 0, 1, 2 };
            profile = ScriptableObject.CreateInstance<HairCardProfileAsset>();
            profile.Configure(HairCardShape.Ribbon, 0.04f, 0f, 4, generateBackfaces: true);
            groom = ScriptableObject.CreateInstance<HairGroomAsset>();
            groom.SetSource(sourceMesh, "mesh:mirror-test", "TestRace", "TestScalp");
            groom.Lods[0].samplesPerCard = 4;
            HairGroup group = groom.Groups[0];
            group.profile = profile;
            group.children.childrenPerGuide = 0;
            group.guides.Clear();
            groom.EnsureIntegrity();
        }

        [TearDown]
        public void TearDown()
        {
            if (stage != null)
            {
                Invoke("EndStroke");
                Invoke("RestoreUnityToolState");
                Invoke("DisposeBuild");
                Object.DestroyImmediate(stage);
            }
            Undo.ClearUndo(groom);
            Object.DestroyImmediate(groom);
            Object.DestroyImmediate(profile);
            Object.DestroyImmediate(sourceMesh);
            HairEditorPreferences.Suspended = preferencesWereSuspended;
        }

        private HairGuide AddGuide(string name, Vector3 root)
        {
            // The evaluator re-roots each guide at its anchor, so the anchor must sit at the root.
            Vector3[] v = sourceMesh.vertices;
            Vector3 barycentric = HairMeshUtility.Barycentric(root, v[0], v[1], v[2]);
            var guide = new HairGuide
            {
                name = name, seed = 17 + name.Length,
                root = HairSurfaceAnchor.Create("mesh:mirror-test", 0, 0, barycentric, 0f, root, Vector3.up)
            };
            for (int i = 0; i < 4; i++)
                guide.points.Add(new HairGuidePoint { position = root + Vector3.up * (0.1f * i), width = 0.02f });
            groom.Groups[0].guides.Add(guide);
            return guide;
        }

        private void CreateStage(HairSceneTool tool, bool mirror)
        {
            groom.EnsureIntegrity();
            HairGroup group = groom.Groups[0];
            layer = HairGroomCommands.AddSculptLayer(groom, group);
            stage = ScriptableObject.CreateInstance<HairCardStage>();
            typeof(HairCardStage).GetField("groom", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, groom);
            stage.WorkflowStep = HairWorkflowStep.Groom;
            stage.BrushRadius = 0.08f; stage.BrushHardness = 1f; stage.BrushStrength = 1f;
            stage.BrushScope = HairBrushScope.DepthVolume;
            stage.SetActiveGroup(group.Id);
            stage.SetActiveLayer(layer.Id);
            Assert.That(stage.BeginLayerEditing(), Is.True);
            stage.RebuildNow();
            stage.SceneTool = tool;
            stage.MirrorSculpt = mirror;
        }

        private void Invoke(string method, params object[] arguments) =>
            typeof(HairCardStage).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage, arguments);

        private void Dab(Vector3 center, Vector3 delta) => Invoke("SculptAt", center, Vector3.forward, delta);

        private Vector3[] Points(HairGuide guide)
        {
            var options = new HairEvaluationOptions { editGroupId = groom.Groups[0].Id, editLayerId = layer.Id };
            return HairGroomEvaluator.Evaluate(groom, options).evaluatedGuides
                .First(curve => curve.parentGuideId == guide.Id).points.Select(p => p.position).ToArray();
        }

        private Vector3 ReflectPoint(Vector3 p)
        {
            Vector3 n = groom.SymmetryPlaneNormal.normalized;
            return p - 2f * Vector3.Dot(p - groom.SymmetryPlanePoint, n) * n;
        }

        private Vector3 ReflectVector(Vector3 v)
        {
            Vector3 n = groom.SymmetryPlaneNormal.normalized;
            return v - 2f * Vector3.Dot(v, n) * n;
        }

        private static void AssertClose(Vector3 actual, Vector3 expected, string message)
        {
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(2e-5f), $"{message}: expected {expected:F5}, got {actual:F5}");
        }

        private void AssertMirroredStroke(HairSceneTool tool, Vector3 delta, bool offsetPlane)
        {
            if (offsetPlane) groom.SetSymmetryPlane(new Vector3(0.1f, 0f, 0f), Vector3.right);
            Vector3 rightRoot = new Vector3(0.45f, 0f, 0f);
            HairGuide right = AddGuide("Right", rightRoot);
            HairGuide left = AddGuide("Left", ReflectPoint(rightRoot));
            CreateStage(tool, true);
            Vector3[] rightBefore = Points(right), leftBefore = Points(left);
            Invoke("BeginStroke", new object[] { null });
            for (int i = 0; i < 3; i++) Dab(rightRoot + Vector3.up * 0.2f, delta);
            Invoke("EndStroke");
            Vector3[] rightAfter = Points(right), leftAfter = Points(left);
            Assert.That(Vector3.Distance(rightAfter[^1], rightBefore[^1]), Is.GreaterThan(0.005f), "The primary dab must move the brushed guide.");
            for (int i = 0; i < rightAfter.Length; i++)
            {
                AssertClose(leftAfter[i] - leftBefore[i], ReflectVector(rightAfter[i] - rightBefore[i]),
                    $"Point {i} of the mirrored guide moves by the reflected displacement");
                AssertClose(leftAfter[i], ReflectPoint(rightAfter[i]), $"Point {i} is the mirror image");
            }
        }

        [TestCase(false)] [TestCase(true)]
        public void MirroredCombMovesTheMirroredGuideByTheReflectedDelta(bool offsetPlane) =>
            AssertMirroredStroke(HairSceneTool.Comb, new Vector3(0.03f, 0f, 0.01f), offsetPlane);

        [TestCase(false)] [TestCase(true)]
        public void MirroredGrabMovesTheMirroredGuideByTheReflectedDelta(bool offsetPlane) =>
            AssertMirroredStroke(HairSceneTool.Grab, new Vector3(0.02f, 0f, 0.015f), offsetPlane);

        [Test]
        public void MirroredLengthChangesBothSidesEqually() =>
            AssertMirroredStroke(HairSceneTool.Length, Vector3.zero, false);

        [Test]
        public void MirrorOffLeavesTheOtherSideUntouched()
        {
            HairGuide right = AddGuide("Right", new Vector3(0.45f, 0f, 0f));
            HairGuide left = AddGuide("Left", new Vector3(-0.45f, 0f, 0f));
            CreateStage(HairSceneTool.Comb, false);
            Vector3[] rightBefore = Points(right), leftBefore = Points(left);
            for (int i = 0; i < 3; i++) Dab(new Vector3(0.45f, 0.2f, 0f), new Vector3(0.03f, 0f, 0.01f));
            Assert.That(Vector3.Distance(Points(right)[^1], rightBefore[^1]), Is.GreaterThan(0.005f));
            Assert.That(Points(left), Is.EqualTo(leftBefore));
            Assert.That(layer.deltas.Select(d => d.guideId), Is.EqualTo(new[] { right.Id }));
        }

        [Test]
        public void CentreLineGuideIsNotMovedTwice()
        {
            HairGuide centre = AddGuide("Centre", Vector3.zero);
            CreateStage(HairSceneTool.Grab, false);
            Vector3 brush = new Vector3(0.02f, 0.2f, 0f), delta = new Vector3(0.02f, 0f, 0.01f);
            Vector3[] before = Points(centre);
            Invoke("BeginStroke", new object[] { null });
            Dab(brush, delta);
            Invoke("EndStroke");
            Vector3[] single = Points(centre);
            Assert.That(Vector3.Distance(single[^1], before[^1]), Is.GreaterThan(0.005f));
            Undo.PerformUndo(); Invoke("OnUndoRedo"); stage.RebuildNow();
            Assert.That(Points(centre), Is.EqualTo(before));

            stage.MirrorSculpt = true;
            Invoke("BeginStroke", new object[] { null });
            Dab(brush, delta);
            Invoke("EndStroke");
            Vector3[] mirrored = Points(centre);
            for (int i = 0; i < mirrored.Length; i++)
                AssertClose(mirrored[i], single[i], $"Centre guide point {i} gets exactly one dab");
        }

        [Test]
        public void OneUndoRestoresBothSides()
        {
            HairGuide right = AddGuide("Right", new Vector3(0.45f, 0f, 0f));
            HairGuide left = AddGuide("Left", new Vector3(-0.45f, 0f, 0f));
            CreateStage(HairSceneTool.Comb, true);
            string original = EditorJsonUtility.ToJson(groom);
            Vector3[] rightBefore = Points(right), leftBefore = Points(left);
            Invoke("BeginStroke", new object[] { null });
            for (int i = 0; i < 4; i++) Dab(new Vector3(0.45f, 0.2f, 0f), new Vector3(0.02f, 0f, 0.01f));
            Invoke("EndStroke");
            Assert.That(layer.deltas.Select(d => d.guideId), Is.EquivalentTo(new[] { right.Id, left.Id }));
            Assert.That(Points(left), Is.Not.EqualTo(leftBefore));
            Undo.PerformUndo(); Invoke("OnUndoRedo"); stage.RebuildNow();
            Assert.That(EditorJsonUtility.ToJson(groom), Is.EqualTo(original));
            Assert.That(Points(right), Is.EqualTo(rightBefore));
            Assert.That(Points(left), Is.EqualTo(leftBefore));
        }

        [Test]
        public void MirroredFreezeAndEraseReachTheOtherSide()
        {
            HairGuide right = AddGuide("Right", new Vector3(0.45f, 0f, 0f));
            HairGuide left = AddGuide("Left", new Vector3(-0.45f, 0f, 0f));
            CreateStage(HairSceneTool.Freeze, true);
            Dab(new Vector3(0.45f, 0.2f, 0f), Vector3.zero);
            Assert.That(right.points[2].freeze, Is.GreaterThan(0.5f));
            Assert.That(left.points[2].freeze, Is.EqualTo(right.points[2].freeze).Within(1e-6f));

            foreach (HairGuide guide in new[] { right, left }) foreach (HairGuidePoint point in guide.points) point.freeze = 0f;
            stage.RebuildNow();
            stage.SceneTool = HairSceneTool.Erase;
            Assert.That(stage.CanEraseGuides, Is.True);
            Invoke("BeginCurveBrushStroke", new Ray(new Vector3(0.3f, 0.2f, -3f), Vector3.forward), new Vector3(0.3f, 0.2f, 0f), Vector3.back, 1f);
            Invoke("DragCurveBrushStroke", new Vector3(0.6f, 0.2f, 0f), Vector3.back);
            Invoke("ReleaseSceneInputCapture", true);
            Assert.That(groom.Groups[0].guides, Is.Empty, "The mirrored erase sweep removes the left guide too.");
        }

        [Test]
        public void MToggleKeepsGrowthPaintCutAndBrushSettingsSeparate()
        {
            AddGuide("Right", new Vector3(0.45f, 0f, 0f));
            CreateStage(HairSceneTool.Comb, false);
            stage.MirrorPaintX = false; stage.MirrorCutX = false;
            Assert.That(HairCardStage.ToolSupportsMirror(HairSceneTool.Comb), Is.True);
            Assert.That(HairCardStage.ToolSupportsMirror(HairSceneTool.Select), Is.False);
            Assert.That(stage.ToggleMirror(HairSceneTool.Grab), Is.True);
            Assert.That(stage.MirrorSculpt && !stage.MirrorPaintX && !stage.MirrorCutX, Is.True);
            Assert.That(stage.IsMirrorOn(HairSceneTool.Smooth), Is.True, "All sculpt brushes share one mirror setting.");
            Assert.That(stage.ToggleMirror(HairSceneTool.PaintGrowth), Is.True);
            Assert.That(stage.MirrorPaintX && stage.MirrorSculpt && !stage.MirrorCutX, Is.True);
            Assert.That(stage.ToggleMirror(HairSceneTool.Cut), Is.True);
            Assert.That(stage.MirrorCutX, Is.True);
            Assert.That(stage.ToggleMirror(HairSceneTool.Helper), Is.False);
            stage.SceneTool = HairSceneTool.Comb;
            Assert.That(stage.SceneHelpText, Does.Contain("M: mirror"));
            string saved = HairPreferenceCodec.Capture(stage, true);
            stage.MirrorSculpt = false;
            HairPreferenceCodec.Restore(stage, saved);
            Assert.That(stage.MirrorSculpt, Is.True, "The brush mirror is remembered with the other tool options.");
        }
    }
}
#endif
