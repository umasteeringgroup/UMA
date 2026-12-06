#if UNITY_INCLUDE_TESTS
using System.Linq;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace UMA.HairCards.Editor.Tests
{
    public sealed partial class HairCoreTests
    {
        private HairHelper BraidSpline()
        {
            var h = Form(HairPopulationSource.Braid); h.points.Clear();
            for (int i = 0; i < 5; i++) h.points.Add(new Vector3((i - 2) * .07f, .04f + .01f * Mathf.Sin(i), 0));
            return h;
        }
        [Test]
        public void BraidSplineFreePlacementMatchesLegacyInterpolationAndDoesNotMutate()
        {
            var h = BraidSpline(); var before = JsonUtility.ToJson(h); var query = new HairRailWorkspace(); query.Prepare(groom, h);
            for (int i = 0; i <= 100; i++) Assert.That(query.Sample(i / 100f, true), Is.EqualTo(HairFormUtility.RailPoint(h.points, i / 100f, true)));
            var a = HairGroomEvaluator.Evaluate(groom); var b = HairGroomEvaluator.Evaluate(groom, new HairEvaluationOptions { sourceToWorld = Matrix4x4.TRS(Vector3.one * 3, Quaternion.Euler(25, 72, -13), new Vector3(.7f, 2, 1.1f)) });
            Assert.That(a.curves.SelectMany(c => c.points).Select(p => p.position), Is.EqualTo(b.curves.SelectMany(c => c.points).Select(p => p.position)));
            Assert.That(JsonUtility.ToJson(h), Is.EqualTo(before));
        }
        [TestCase(true)]
        public void BraidSplineSurfaceOffsetsAreSourceSpaceDistances(bool custom)
        {
            var h = BraidSpline(); h.rail.followSurface = true; h.rail.surfaceOffset = .012f;
            if (custom)
            {
                h.rail.surfaceMesh = sourceMesh; h.rail.surfacePosition = new Vector3(.1f, .2f, -.1f);
                h.rail.surfaceRotation = Quaternion.Euler(40, 30, 10); h.rail.surfaceScale = new Vector3(2, .7f, 1.3f);
                for (int i = 0; i < h.points.Count; i++) h.points[i] = h.rail.SurfaceMatrix.MultiplyPoint3x4(h.points[i]);
            }
            var query = new HairRailWorkspace(); query.Prepare(groom, h);
            var matrix = h.rail.SurfaceMatrix; var normal = matrix.inverse.transpose.MultiplyVector(Vector3.up).normalized;
            for (int i = 0; i <= 100; i++) Assert.That(Vector3.Dot(query.Sample(i / 100f, true) - matrix.MultiplyPoint3x4(Vector3.zero), normal), Is.EqualTo(.012f).Within(1e-5f));
            Assert.That(HairGroomEvaluator.Evaluate(groom).warnings, Is.Empty);
        }
        [Test]
        public void BraidSplineParentBindingAndDetachingPreserveShape()
        {
            var h = BraidSpline(); var target = HairGroomCommands.AddHelper(groom, HairHelperType.BindingRing, Vector3.one);
            target.rotation = Quaternion.Euler(12,90,7); target.scale = new Vector3(2,1,.7f);
            var query = new HairRailWorkspace(); query.Prepare(groom,h); var before = query.Sample(.37f,true);
            HairRailUtility.BindParent(groom,h,target.Id); query.Prepare(groom,h); Assert.That(Vector3.Distance(before,query.Sample(.37f,true)),Is.LessThan(1e-6f));
            target.position += Vector3.up * .2f; query.Prepare(groom,h); Assert.That(Vector3.Distance(before+Vector3.up*.2f,query.Sample(.37f,true)),Is.LessThan(1e-6f));
            HairRailUtility.BindParent(groom,h,null); query.Prepare(groom,h); var detached=query.Sample(.37f,true);
            target.position += Vector3.right; query.Prepare(groom,h); Assert.That(query.Sample(.37f,true),Is.EqualTo(detached));
        }
        [Test]
        public void BraidSplineMissingTargetsAndRemovedMeshWarnWithoutThrowing()
        {
            var h=BraidSpline();h.rail.followSurface=true;h.rail.tip.attachment=HairRailAttachment.Helper;h.rail.tip.helperId="missing";
            var query=new HairRailWorkspace();query.Prepare(groom,h);groom.SetSource(null,"none");
            var warnings=new System.Collections.Generic.List<string>();query.Prepare(groom,h,warnings);
            Assert.That(warnings.Count,Is.GreaterThanOrEqualTo(2));Assert.That(float.IsFinite(query.Sample(.5f,true).sqrMagnitude),Is.True);
            groom.SetSource(sourceMesh,"restored");query.Prepare(groom,h);Assert.That(query.Sample(.5f,true).y,Is.EqualTo(h.rail.surfaceOffset).Within(1e-6f));
        }
        [Test]
        public void BunBraidExtractionCreatesIndependentParentedRailAndSupportsUndo()
        {
            var bun=HairGroomCommands.AddHelper(groom,HairHelperType.Bun,Vector3.up*.2f);
            var group=groom.Groups[0];group.generation.enabled=true;group.generation.cards.source=HairPopulationSource.Bun;
            group.generation.cards.form.bunPart=HairBunPart.SurroundingBraid;group.generation.cards.form.helperIds.Add(bun.Id);
            Undo.ClearUndo(groom);Undo.IncrementCurrentGroup();
            var rail=HairBraidSplineEditor.ExtractBunBraid(groom,bun);Assert.That(rail.points.Count,Is.EqualTo(17));
            Assert.That(group.generation.cards.source,Is.EqualTo(HairPopulationSource.Braid));Assert.That(rail.rail.parentHelperId,Is.EqualTo(bun.Id));
            var snapshot=JsonUtility.ToJson(bun);var stage=CreateEditingStage();
            try { stage.FormEditAll=true;var start=rail.points[0];HairBraidSplineEditor.Move(stage,rail,0,start,start-Vector3.up*.01f);
                Assert.That(rail.points[0],Is.EqualTo(start-Vector3.up*.01f));Assert.That(JsonUtility.ToJson(bun),Is.EqualTo(snapshot));
                Undo.FlushUndoRecordObjects();Undo.PerformUndo();Assert.That(groom.SharedHelpers.Count,Is.EqualTo(1));
                Assert.That(groom.Groups[0].generation.cards.source,Is.EqualTo(HairPopulationSource.Bun)); }
            finally {DestroyEditingStage(stage);}
        }
    }
}
#endif
