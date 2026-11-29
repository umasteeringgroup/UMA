#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UMA.HairCards.Runtime;

namespace UMA.HairCards.Editor.Tests
{
    /// <summary>Direct card editing (HairCardEdits, HairCardEditCommands). Works on an in-memory
    /// copy of an example groom; the asset itself is never changed or saved.</summary>
    public sealed class HairCardEditTests
    {
        private const string ExamplePath = "Assets/UMAProjectData/HairCards/Examples/ShortHairPart/ShortHairPart_HairGroom.asset";
        // Surface fields are cached per group; sharing the workspace keeps the fixture fast.
        private static HairEvaluationWorkspace workspace;
        private HairGroomAsset groom;
        private HairGroup group;

        [SetUp]
        public void SetUp()
        {
            var asset = AssetDatabase.LoadAssetAtPath<HairGroomAsset>(ExamplePath);
            if (asset == null) Assert.Ignore("Example groom not found: " + ExamplePath);
            groom = Object.Instantiate(asset);
            groom.name = asset.name + " (card edit test copy)";
            groom.EnsureIntegrity();
            group = groom.Groups[0];
            workspace ??= new HairEvaluationWorkspace();
        }

        [TearDown]
        public void TearDown()
        {
            if (groom != null) { Undo.ClearUndo(groom); Object.DestroyImmediate(groom); }
        }

        private HairEvaluationResult Evaluate(HairGroomAsset target = null) =>
            HairGroomEvaluator.Evaluate(target ?? groom, new HairEvaluationOptions(), workspace);

        private static HairCardMeshBuildResult Build(HairEvaluationResult result) =>
            HairCardMeshGenerator.Build(result, "Card edit test", true);

        private HairEvaluatedCurve Card(HairEvaluationResult result, int index) =>
            result.curves.Where(c => c.groupId == group.Id).ElementAt(index);

        private static HairEvaluatedCurve ByKey(HairEvaluationResult result, string key) => result.curves.FirstOrDefault(c => c.curveId == key);

        private static HairCardSpan Span(HairCardMeshBuildResult build, string key) => build.cards.First(span => span.curve.curveId == key);

        private static List<Vector3> Vertices(HairCardMeshBuildResult build, HairCardSpan span)
        {
            var vertices = new List<Vector3>(); build.mesh.GetVertices(vertices);
            return vertices.GetRange(span.vertexStart, span.vertexCount);
        }

        private static List<Vector2> Uvs(HairCardMeshBuildResult build, HairCardSpan span)
        {
            var uvs = new List<Vector2>(); build.mesh.GetUVs(0, uvs);
            return uvs.GetRange(span.vertexStart, span.vertexCount);
        }

        private static List<Vector3> RootRow(HairCardMeshBuildResult build, HairCardSpan span)
        {
            var vertices = new List<Vector3>(); build.mesh.GetVertices(vertices);
            var row = new List<Vector3>();
            for (int i = span.vertexStart; i < span.vertexStart + span.vertexCount; i++)
                if (build.localUvs[i].y <= 0f) row.Add(vertices[i]);
            return row;
        }

        private static void AssertSameMesh(HairCardMeshBuildResult a, HairCardMeshBuildResult b)
        {
            Assert.That(b.mesh.vertices, Is.EqualTo(a.mesh.vertices), "vertices");
            Assert.That(b.mesh.uv, Is.EqualTo(a.mesh.uv), "uvs");
            Assert.That(b.mesh.subMeshCount, Is.EqualTo(a.mesh.subMeshCount));
            for (int i = 0; i < a.mesh.subMeshCount; i++) Assert.That(b.mesh.GetTriangles(i), Is.EqualTo(a.mesh.GetTriangles(i)), "triangles " + i);
        }

        /// <summary>Every card except <paramref name="key"/> keeps exactly the same vertices.</summary>
        private static void AssertOtherCardsUnchanged(HairCardMeshBuildResult before, HairCardMeshBuildResult after, string key)
        {
            var a = new List<Vector3>(); before.mesh.GetVertices(a);
            var b = new List<Vector3>(); after.mesh.GetVertices(b);
            var spans = after.cards.ToDictionary(span => span.curve.groupId + "|" + span.curve.curveId);
            foreach (HairCardSpan span in before.cards)
            {
                if (span.curve.curveId == key) continue;
                HairCardSpan other = spans[span.curve.groupId + "|" + span.curve.curveId];
                Assert.That(other.vertexCount, Is.EqualTo(span.vertexCount));
                for (int i = 0; i < span.vertexCount; i++)
                    if (a[span.vertexStart + i] != b[other.vertexStart + i])
                        Assert.Fail($"Card {span.curve.curveId} changed although only {key} was edited.");
            }
        }

        [Test]
        public void NoEditsAndOrphanOnlyEditsLeaveTheMeshIdentical()
        {
            HairEvaluationResult plain = Evaluate();
            Assert.That(plain.appliedCardEditCount + plain.extraCardCount + plain.orphanedCardEdits.Count + plain.hiddenCards.Count, Is.Zero);
            HairCardMeshBuildResult baseline = Build(plain);
            try
            {
                string realKey = Card(plain, 3).curveId;
                group.cardEdits.Add(new HairCardEdit { cardKey = "no-such-population:12", hidden = true });
                group.cardEdits.Add(new HairCardEdit { cardKey = realKey, widthScale = 3f, rootRecorded = true, rootPosition = new Vector3(50f, 50f, 50f) });
                HairEvaluationResult edited = Evaluate();
                Assert.That(edited.orphanedCardEdits.Count, Is.EqualTo(2));
                Assert.That(edited.appliedCardEditCount, Is.Zero);
                Assert.That(HairCardEdits.CountOrphans(edited, group), Is.EqualTo(2));
                using HairCardMeshBuildResult rebuilt = Build(edited);
                AssertSameMesh(baseline, rebuilt);
                group.cardEdits.Clear();
                using HairCardMeshBuildResult cleared = Build(Evaluate());
                AssertSameMesh(baseline, cleared);
            }
            finally { baseline.Dispose(); }
        }

        [Test]
        public void KeysAreStableAcrossEvaluationsAndCopies()
        {
            HairEvaluationResult first = Evaluate(), second = HairGroomEvaluator.Evaluate(groom);
            HairGroomAsset copy = Object.Instantiate(groom);
            try
            {
                HairEvaluationResult third = Evaluate(copy);
                Assert.That(second.curves.Select(c => c.curveId), Is.EqualTo(first.curves.Select(c => c.curveId)));
                Assert.That(third.curves.Select(c => c.curveId), Is.EqualTo(first.curves.Select(c => c.curveId)));
                Assert.That(third.curves.Select(c => c.points[0].position), Is.EqualTo(first.curves.Select(c => c.points[0].position)));
                Assert.That(first.curves.Select(c => c.groupId + "|" + c.curveId).Distinct().Count(), Is.EqualTo(first.curves.Count), "Keys are unique.");
            }
            finally { Object.DestroyImmediate(copy); }
        }

        [Test]
        public void HideRemovesExactlyOneCardAndShowRestoresIt()
        {
            HairEvaluationResult before = Evaluate();
            HairEvaluatedCurve card = Card(before, 5);
            string key = card.curveId;
            Assert.That(HairCardEditCommands.SetHidden(groom, group, card, true), Is.Not.Null);
            HairEvaluationResult after = Evaluate();
            Assert.That(after.curves.Count, Is.EqualTo(before.curves.Count - 1));
            Assert.That(ByKey(after, key), Is.Null);
            Assert.That(after.hiddenCards.Select(c => c.curveId), Is.EqualTo(new[] { key }));
            Assert.That(after.curves.Select(c => c.curveId), Is.EqualTo(before.curves.Select(c => c.curveId).Where(id => id != key)));
            HairCardEditCommands.SetHidden(groom, group, after.hiddenCards[0], false);
            Assert.That(group.cardEdits, Is.Empty, "An edit that changes nothing is removed.");
            Assert.That(Evaluate().curves.Count, Is.EqualTo(before.curves.Count));
        }

        [TestCase("width")] [TestCase("twist")] [TestCase("lift")] [TestCase("shape")]
        public void EditChangesOnlyThatCardAndKeepsItsRoot(string kind)
        {
            HairEvaluationResult plain = Evaluate();
            using HairCardMeshBuildResult before = Build(plain);
            HairEvaluatedCurve card = Card(plain, 7);
            string key = card.curveId;
            switch (kind)
            {
                case "width": HairCardEditCommands.SetWidthScale(groom, group, card, 2.5f); break;
                case "twist": HairCardEditCommands.SetTwist(groom, group, card, 90f); break;
                case "lift": HairCardEditCommands.SetLift(groom, group, card, 0.01f); break;
                default:
                    HairCardEditCommands.SetShapeOffset(groom, group, card, 1, new Vector3(0.01f, 0f, 0f));
                    HairCardEditCommands.SetShapeOffset(groom, group, card, 2, new Vector3(0f, -0.02f, 0.01f));
                    break;
            }
            HairEvaluationResult editedResult = Evaluate();
            Assert.That(editedResult.appliedCardEditCount, Is.EqualTo(1));
            using HairCardMeshBuildResult after = Build(editedResult);
            AssertOtherCardsUnchanged(before, after, key);
            HairCardSpan a = Span(before, key), b = Span(after, key);
            Assert.That(Vertices(after, b), Is.Not.EqualTo(Vertices(before, a)), "The edited card changed.");
            List<Vector3> rootBefore = RootRow(before, a), rootAfter = RootRow(after, b);
            Assert.That(rootAfter.Count, Is.EqualTo(rootBefore.Count).And.GreaterThan(0));
            Vector3 centreBefore = rootBefore.Aggregate(Vector3.zero, (s, v) => s + v) / rootBefore.Count;
            Vector3 centreAfter = rootAfter.Aggregate(Vector3.zero, (s, v) => s + v) / rootAfter.Count;
            // The root point never moves. Root vertices follow the card's root frame, which a reshaped
            // card can turn by a hair (well under a millimetre); a wider card has a wider root row.
            const float rootTolerance = 0.0002f;
            Assert.That(Vector3.Distance(centreBefore, centreAfter), Is.LessThan(kind == "width" ? 0.002f : rootTolerance), "The root stays where it was on the scalp.");
            // A reshaped card leaves the scalp in a new direction, so its root row may turn about the
            // root point; it must not lift off or sink into the scalp.
            var scalp = new HairMeshRaycaster(groom.SourceMesh);
            for (int i = 0; i < rootBefore.Count; i++)
            {
                Assert.That(scalp.ClosestPoint(rootBefore[i], out HairMeshRaycastHit hitBefore), Is.True);
                Assert.That(scalp.ClosestPoint(rootAfter[i], out HairMeshRaycastHit hitAfter), Is.True);
                Assert.That(Mathf.Abs(Vector3.Distance(hitAfter.Point, rootAfter[i]) - Vector3.Distance(hitBefore.Point, rootBefore[i])),
                    // A 2.5x wider flat root row spans more of the curved scalp, so its ends sit a little higher.
                    Is.LessThan(kind == "width" ? 0.0015f : kind == "shape" ? 0.0005f : rootTolerance), "Root vertices stay on the scalp.");
                if (kind == "twist" || kind == "lift")
                    Assert.That(Vector3.Distance(rootBefore[i], rootAfter[i]), Is.LessThan(rootTolerance), "Twist and lift fade in from a fixed root.");
            }
            Assert.That(ByKey(editedResult, key).points[0].position, Is.EqualTo(card.points[0].position));
        }

        [Test]
        public void PinnedStripChangesOnlyThatCardsUvs()
        {
            HairEvaluationResult plain = Evaluate();
            using HairCardMeshBuildResult before = Build(plain);
            HairEvaluatedCurve card = Card(plain, 2);
            HairCardSpan span = Span(before, card.curveId);
            Assert.That(group.atlas, Is.Not.Null);
            HairAtlasRegion other = group.atlas.regions.First(region => region != null && region.Id != span.uvSetId);
            Assert.That(HairCardEdits.ResolveRegionId(card), Is.EqualTo(span.uvSetId), "Resolve matches the mesh builder.");
            HairCardEditCommands.SetStrip(groom, group, card, other.Id);
            using HairCardMeshBuildResult after = Build(Evaluate());
            HairCardSpan edited = Span(after, card.curveId);
            Assert.That(edited.uvSetId, Is.EqualTo(other.Id));
            Assert.That(after.mesh.vertices, Is.EqualTo(before.mesh.vertices), "Only UVs change.");
            Assert.That(Uvs(after, edited), Is.Not.EqualTo(Uvs(before, span)));
            var uvA = before.mesh.uv; var uvB = after.mesh.uv;
            for (int i = 0; i < uvA.Length; i++)
                if (i < edited.vertexStart || i >= edited.vertexStart + edited.vertexCount)
                    Assert.That(uvB[i], Is.EqualTo(uvA[i]), "Other cards keep their UVs.");
            // RefreshAtlasUvs (atlas edits without re-evaluation) keeps the pin.
            HairCardMeshGenerator.RefreshAtlasUvs(after, groom);
            Assert.That(Span(after, card.curveId).uvSetId, Is.EqualTo(other.Id));
        }

        [Test]
        public void DuplicateAndFillBetweenAddInterpolatedCards()
        {
            HairEvaluationResult plain = Evaluate();
            HairEvaluatedCurve a = Card(plain, 0);
            HairEvaluatedCurve b = plain.curves.Where(c => c.groupId == group.Id && c != a)
                .OrderBy(c => Mathf.Abs(Vector3.Distance(c.points[0].position, a.points[0].position) - 0.015f)).First();
            HairExtraCard copy = HairCardEditCommands.Duplicate(groom, group, a);
            Assert.That(copy, Is.Not.Null);
            List<HairExtraCard> filled = HairCardEditCommands.FillBetween(groom, group, a, b, 3);
            Assert.That(filled.Count, Is.EqualTo(3));
            Assert.That(group.extraCards.Count, Is.EqualTo(4));
            HairEvaluationResult edited = Evaluate();
            Assert.That(edited.curves.Count, Is.EqualTo(plain.curves.Count + 4));
            Assert.That(edited.extraCardCount, Is.EqualTo(4));
            HairEvaluatedCurve duplicate = ByKey(edited, copy.Key);
            Assert.That(duplicate, Is.Not.Null);
            float rootShift = Vector3.Distance(duplicate.points[0].position, a.points[0].position);
            Assert.That(rootShift, Is.InRange(0.001f, 0.008f), "A few millimetres to the side.");
            Assert.That(Mathf.Abs(duplicate.Length - a.Length), Is.LessThan(a.Length * 0.02f + 1e-4f), "Same shape.");
            var surface = new HairMeshRaycaster(groom.SourceMesh);
            foreach (HairExtraCard extra in group.extraCards)
            {
                Assert.That(surface.ClosestPoint(extra.RootPosition, out HairMeshRaycastHit hit), Is.True);
                Assert.That(Vector3.Distance(hit.Point, extra.RootPosition), Is.LessThan(1e-4f), "Roots are on the scalp.");
                Assert.That(extra.rootAnchor.IsValid, Is.True);
            }
            HairEvaluatedCurve middle = ByKey(edited, filled[1].Key);
            Vector3 midpoint = (a.points[0].position + b.points[0].position) * 0.5f;
            Assert.That(Vector3.Distance(middle.points[0].position, midpoint), Is.LessThan(0.004f));
            Vector3 tipMid = (a.points[a.points.Count - 1].position + b.points[b.points.Count - 1].position) * 0.5f;
            Assert.That(Vector3.Distance(middle.points[middle.points.Count - 1].position, tipMid), Is.LessThan(0.008f));
            float widthA = a.points[0].width, widthB = b.points[0].width;
            Assert.That(middle.points[0].width, Is.InRange(Mathf.Min(widthA, widthB) - 1e-6f, Mathf.Max(widthA, widthB) + 1e-6f));
            using HairCardMeshBuildResult build = Build(edited);
            Assert.That(build.cardCount, Is.EqualTo(edited.curves.Count), "Added cards are meshed like generated ones.");
            // Edits apply to added cards too, and deleting one removes its edit.
            HairCardEditCommands.SetWidthScale(groom, group, duplicate, 2f);
            Assert.That(Evaluate().appliedCardEditCount, Is.EqualTo(1));
            Assert.That(HairCardEditCommands.DeleteExtraCard(groom, group, copy.Key), Is.True);
            Assert.That(group.extraCards.Count, Is.EqualTo(3));
            Assert.That(group.cardEdits, Is.Empty);
        }

        [Test]
        public void ChangedKeyIsReattachedByRootOrOrphaned()
        {
            HairEvaluationResult plain = Evaluate();
            HairEvaluatedCurve target = Card(plain, 10), other = Card(plain, 11);
            HairCardEditCommands.SetHidden(groom, group, target, true);
            HairCardEdit edit = group.cardEdits.Single();
            Assert.That(edit.rootRecorded, Is.True);
            Assert.That(edit.rootPosition, Is.EqualTo(target.points[0].position));
            string source = target.curveId.Substring(0, target.curveId.LastIndexOf(':'));
            // Renumbered: the old number is gone, the root is still there.
            edit.cardKey = source + ":999999";
            HairEvaluationResult renumbered = Evaluate();
            Assert.That(renumbered.rematchedCardEditCount, Is.EqualTo(1));
            Assert.That(ByKey(renumbered, target.curveId), Is.Null, "Re-attached to the card at the stored root.");
            Assert.That(renumbered.hiddenCards.Single().AppliedCardEditKey, Is.EqualTo(edit.cardKey));
            // The number now names a different root: it is not trusted, the stored root wins.
            edit.cardKey = other.curveId;
            HairEvaluationResult moved = Evaluate();
            Assert.That(ByKey(moved, other.curveId), Is.Not.Null, "The card that only shares the number is untouched.");
            Assert.That(ByKey(moved, target.curveId), Is.Null);
            // Editing the re-attached card moves the edit to the card's current key.
            HairCardEditCommands.SetHidden(groom, group, moved.hiddenCards.Single(), true);
            Assert.That(group.cardEdits.Single().cardKey, Is.EqualTo(target.curveId));
            // A different population is never a match: orphaned, kept, not applied.
            edit = group.cardEdits.Single();
            edit.cardKey = "another-population:3";
            HairEvaluationResult orphaned = Evaluate();
            Assert.That(orphaned.orphanedCardEdits, Is.EqualTo(new[] { edit }));
            Assert.That(orphaned.curves.Count, Is.EqualTo(plain.curves.Count));
            Assert.That(group.cardEdits.Count, Is.EqualTo(1));
        }

        [Test]
        public void RemoveOrphansAndClearAll()
        {
            HairEvaluationResult plain = Evaluate();
            HairEvaluatedCurve card = Card(plain, 1);
            HairCardEditCommands.SetTwist(groom, group, card, 30f);
            group.cardEdits.Add(new HairCardEdit { cardKey = "gone:1", lift = 0.002f });
            HairCardEditCommands.Duplicate(groom, group, card);
            Assert.That(HairCardEditCommands.RemoveOrphanedEdits(groom, group), Is.EqualTo(1));
            Assert.That(group.cardEdits.Select(e => e.cardKey), Is.EqualTo(new[] { card.curveId }));
            Assert.That(HairCardEditCommands.ClearAll(groom, group), Is.EqualTo(2));
            Assert.That(group.cardEdits, Is.Empty);
            Assert.That(group.extraCards, Is.Empty);
            Assert.That(Evaluate().curves.Count, Is.EqualTo(plain.curves.Count));
        }

        [Test]
        public void UndoRestoresCardEdits()
        {
            HairEvaluationResult plain = Evaluate();
            HairEvaluatedCurve card = Card(plain, 4);
            string original = EditorJsonUtility.ToJson(groom);
            // Revert only our own undo groups, never something else in the shared Editor.
            Undo.IncrementCurrentGroup();
            int widthGroup = Undo.GetCurrentGroup();
            HairCardEditCommands.SetWidthScale(groom, group, card, 1.7f);
            Undo.IncrementCurrentGroup();
            int duplicateGroup = Undo.GetCurrentGroup();
            HairCardEditCommands.Duplicate(groom, group, card);
            Assert.That(EditorJsonUtility.ToJson(groom), Is.Not.EqualTo(original));
            Undo.RevertAllDownToGroup(duplicateGroup);
            group = groom.Groups[0]; // undo may deserialize into new group objects
            Assert.That(group.extraCards, Is.Empty);
            Assert.That(group.cardEdits.Count, Is.EqualTo(1));
            Undo.RevertAllDownToGroup(widthGroup);
            Assert.That(EditorJsonUtility.ToJson(groom), Is.EqualTo(original));
            Assert.That(Evaluate().appliedCardEditCount, Is.Zero);
        }

        [Test]
        public void RuntimeGenerateIncludesEdits()
        {
            HairEvaluationResult plain = Evaluate();
            HairEvaluatedCurve hide = Card(plain, 6), widen = Card(plain, 8);
            HairCardEditCommands.SetHidden(groom, group, hide, true);
            HairCardEditCommands.SetWidthScale(groom, group, widen, 2f);
            HairCardEditCommands.Duplicate(groom, group, widen);
            using HairGroomRuntimeAPI.GeneratedHair generated = HairGroomRuntimeAPI.Generate(groom);
            Assert.That(generated.Evaluation.curves.Count, Is.EqualTo(plain.curves.Count));
            Assert.That(generated.Evaluation.curves.Any(c => c.curveId == hide.curveId), Is.False);
            Assert.That(generated.Evaluation.extraCardCount, Is.EqualTo(1));
            Assert.That(generated.Evaluation.appliedCardEditCount, Is.EqualTo(2));
            using HairCardMeshBuildResult editor = Build(Evaluate());
            Assert.That(generated.Mesh.vertices, Is.EqualTo(editor.mesh.vertices), "Runtime and editor build the same cards.");
        }

        [Test]
        public void ReplacingGenerationKeepsEditsAsOrphans()
        {
            HairEvaluationResult plain = Evaluate();
            HairCardEditCommands.SetHidden(groom, group, Card(plain, 0), true);
            HairCardEditCommands.Duplicate(groom, group, Card(plain, 1));
            group.generation = new HairGenerationPipeline { enabled = true };
            HairEvaluationResult replaced = null;
            Assert.DoesNotThrow(() => replaced = Evaluate());
            Assert.That(group.cardEdits.Count, Is.EqualTo(1));
            Assert.That(group.extraCards.Count, Is.EqualTo(1));
            Assert.That(replaced.orphanedCardEdits.Count, Is.EqualTo(1), "New population ids: the hide edit is orphaned, not re-attached.");
            Assert.That(replaced.extraCardCount, Is.EqualTo(1), "Added cards do not depend on generation.");
        }

        [Test]
        public void CardsToolIsVisibleInSimpleModeAndBelongsToCards()
        {
            bool? before = HairEditorPreferences.SimpleModeOverride;
            try
            {
                HairEditorPreferences.SimpleModeOverride = true;
                Assert.That(HairSimpleMode.IsToolVisible(HairSceneTool.EditCards), Is.True);
                Assert.That(HairWorkflowState.StepForTool(HairSceneTool.EditCards, HairWorkflowStep.Groom), Is.EqualTo(HairWorkflowStep.Cards));
                Assert.That(HairWorkflowState.IsToolAllowed(HairWorkflowStep.Cards, HairSceneTool.EditCards), Is.True);
                Assert.That(HairWorkflowState.IsGroomTool(HairSceneTool.EditCards), Is.False);
                Assert.That((int)HairSceneTool.Erase, Is.EqualTo(16), "Existing tool values are unchanged.");
                Assert.That((int)HairSceneTool.EditCards, Is.EqualTo(17));
            }
            finally { HairEditorPreferences.SimpleModeOverride = before; }
        }

        [Test]
        public void ShapeOffsetIsZeroAtRootAndHitsTheHandles()
        {
            Vector3 a = new Vector3(1, 0, 0), b = new Vector3(0, 2, 0), c = new Vector3(0, 0, 3);
            Assert.That(HairCardEdits.ShapeOffset(0f, a, b, c), Is.EqualTo(Vector3.zero));
            Assert.That(Vector3.Distance(HairCardEdits.ShapeOffset(1f / 3f, a, b, c), a), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(HairCardEdits.ShapeOffset(2f / 3f, a, b, c), b), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(HairCardEdits.ShapeOffset(1f, a, b, c), c), Is.LessThan(1e-5f));
            Assert.That(HairCardEdits.ShapeOffset(0.01f, a, b, c).magnitude, Is.LessThan(0.01f), "Leaves the scalp in its own direction.");
        }
    }
}
#endif
