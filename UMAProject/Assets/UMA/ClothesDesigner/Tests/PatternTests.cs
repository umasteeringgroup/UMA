#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor.Tests
{
    /// <summary>Patterns: curves, sizes, edits, and keeping ids through copies and reloads.</summary>
    public sealed class PatternTests
    {
        private readonly List<Object> made = new List<Object>();

        [TearDown]
        public void Clean()
        {
            foreach (Object o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
        }

        private ClothesPattern Vest()
        {
            ClothesPattern p = VestPattern.Create();
            made.Add(p);
            return p;
        }

        [Test]
        public void Chest_96PlusEase8_GivesHalves26cmWide_108Gives29()
        {
            // The plan's worked example: a 96 cm chest with 8 cm of ease is 104 cm round, 52 cm per panel,
            // 26 cm per mirrored half. A 108 cm chest gives 58 cm per panel, 29 per half.
            ClothesPattern vest = Vest();
            var body = new BodyLandmarks { valid = true, chestCm = 96f, shoulderTopY = 1.5f, waistY = 1.1f };
            PieceScale[] scales = PatternGeometry.Evaluate(vest, body, null, null);
            List<Vector2> outline = PatternGeometry.SampleOutline(vest.pieces[0], 0.25f, scales[0]);
            // The chest line is drawn at 32 cm; the length size moves it with the rest of the piece.
            PatternGeometry.WidthAt(outline, 32f * scales[0].sy, out float min, out float max);
            Assert.That((max - min) * 0.5f, Is.EqualTo(26f).Within(0.05f));

            body.chestCm = 108f;
            scales = PatternGeometry.Evaluate(vest, body, null, null);
            outline = PatternGeometry.SampleOutline(vest.pieces[0], 0.25f, scales[0]);
            PatternGeometry.WidthAt(outline, 32f * scales[0].sy, out min, out max);
            Assert.That((max - min) * 0.5f, Is.EqualTo(29f).Within(0.05f));
        }

        [Test]
        public void MoveEdge_MovesBothItsEnds_ACurvedEdgeKeepsItsShape_AndTheLastEdgeEndsAtTheFirstPoint()
        {
            PatternPiece piece = PatternEditing.NewRectanglePiece("Box", new Rect(0f, 0f, 10f, 20f));
            int n = piece.points.Count;
            var before = new List<Vector2>();
            foreach (PatternPoint p in piece.points) before.Add(p.position);
            piece.edges[1].curved = true;
            piece.edges[1].handleA = new Vector2(2f, 3f);
            piece.edges[1].handleB = new Vector2(-1f, 4f);
            PatternGeometry.EdgeControlPoints(piece, 1, PieceScale.Identity, out Vector2 a0, out Vector2 a1, out Vector2 a2, out Vector2 a3, out _);
            var delta = new Vector2(3f, -1f);
            PatternEditing.MoveEdge(piece, 1, delta);
            for (int i = 0; i < n; i++)
                Assert.That((piece.points[i].position - (i == 1 || i == 2 ? before[i] + delta : before[i])).magnitude, Is.LessThan(1e-5f), "point " + i);
            PatternGeometry.EdgeControlPoints(piece, 1, PieceScale.Identity, out Vector2 b0, out Vector2 b1, out Vector2 b2, out Vector2 b3, out _);
            Assert.That(((b1 - b0) - (a1 - a0)).magnitude, Is.LessThan(1e-5f), "the curve keeps its shape");
            Assert.That(((b2 - b3) - (a2 - a3)).magnitude, Is.LessThan(1e-5f));
            PatternEditing.MoveEdge(piece, n - 1, delta);
            Assert.That((piece.points[n - 1].position - (before[n - 1] + delta)).magnitude, Is.LessThan(1e-5f));
            Assert.That((piece.points[0].position - (before[0] + delta)).magnitude, Is.LessThan(1e-5f), "the last edge ends at the first point");
            Vector2 third = piece.points[2].position;
            PatternEditing.MoveEdge(piece, n, delta);
            PatternEditing.MoveEdge(piece, -1, delta);
            Assert.That(piece.points[2].position, Is.EqualTo(third), "no such edge: nothing moves");
        }

        [Test]
        public void MirrorCopy_IsCounterClockwise_SameArea_NewIds()
        {
            ClothesPattern vest = Vest();
            PatternPiece front = vest.pieces[0];
            PatternPiece copy = PatternEditing.MirrorCopy(front, "Copy");
            float a0 = PatternGeometry.SignedArea(PatternGeometry.SampleOutline(front, 0.5f, null));
            float a1 = PatternGeometry.SignedArea(PatternGeometry.SampleOutline(copy, 0.5f, null));
            Assert.That(a1, Is.EqualTo(a0).Within(a0 * 0.01f));
            Assert.That(copy.id, Is.Not.EqualTo(front.id));
            Assert.That(copy.mirrorOf, Is.EqualTo(front.id));
            for (int i = 0; i < copy.edges.Count; i++) Assert.That(copy.edges[i].id, Is.Not.EqualTo(front.edges[i].id));
        }

        [Test]
        public void Sew_RefusesOpeningsAndEdgesAlreadySewn()
        {
            ClothesPattern vest = Vest();
            Assert.That(PatternEditing.Sew(vest, vest.pieces[0], 0, vest.pieces[1], 0, out string why), Is.Null);
            Assert.That(why, Does.Contain("opening"));
            Assert.That(PatternEditing.Sew(vest, vest.pieces[0], 1, vest.pieces[1], 1, out why), Is.Null);
            Assert.That(why, Does.Contain("already sewn"));
        }

        [Test]
        public void Revision_IgnoresTheUvLayoutAndNames()
        {
            ClothesPattern vest = Vest();
            string before = vest.ComputeRevision();
            UvLayout.Repack(vest);
            vest.pieces[0].name = "Renamed";
            vest.notes = "changed";
            Assert.That(vest.ComputeRevision(), Is.EqualTo(before));
        }

        [Test]
        public void Copy_KeepsEveryIdAndValue()
        {
            ClothesPattern vest = Vest();
            ClothesPattern copy = Object.Instantiate(vest);
            made.Add(copy);
            Assert.That(JsonUtility.ToJson(copy), Is.EqualTo(JsonUtility.ToJson(vest)));
            Assert.That(copy.ComputeRevision(), Is.EqualTo(vest.ComputeRevision()));
        }

        [Test]
        public void Migrate_GivesMissingIdsAndSettings()
        {
            ClothesPattern vest = Vest();
            vest.pieces[0].id = null;
            vest.pieces[0].edges[2].id = "";
            vest.uvLayout = null;
            vest.schemaVersion = 0;
            List<string> notes = vest.Migrate();
            Assert.That(vest.pieces[0].id, Is.Not.Empty);
            Assert.That(vest.pieces[0].edges[2].id, Is.Not.Empty);
            Assert.That(vest.uvLayout, Is.Not.Null);
            Assert.That(vest.schemaVersion, Is.EqualTo(ClothesPattern.CurrentSchemaVersion));
            Assert.That(notes, Is.Not.Empty);
        }
    }
}
#endif
