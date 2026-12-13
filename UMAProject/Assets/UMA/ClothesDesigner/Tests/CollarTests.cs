#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor.Tests
{
    /// <summary>Per-piece mesh detail, interfacing and folded seams: what a shirt collar is made with.</summary>
    public sealed class CollarTests
    {
        private readonly List<Object> made = new List<Object>();
        private readonly List<FitSession> sessions = new List<FitSession>();

        [TearDown]
        public void Clean()
        {
            foreach (FitSession s in sessions) s.Dispose();
            sessions.Clear();
            foreach (Object o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
        }

        private ClothesPattern Vest(System.Action<ClothesPattern> change = null)
        {
            ClothesPattern p = VestPattern.Create();
            made.Add(p);
            change?.Invoke(p);
            return p;
        }

        private static PatternMesh Mesh(ClothesPattern p) => PatternMesher.Build(p, PatternGeometry.Evaluate(p, null, null, null), 2f);

        private static int VerticesOf(PatternMesh m, int piece) => m.pieceCount[piece];

        [Test]
        public void FoldedSeam_HoldsTheTurnAsLaidOut()
        {
            // A band with a leaf turned down over it, both laid round the capsule.
            using var capsule = new CapsuleBodyFixture();
            var b = new PatternBuilder("Folded", "test");
            PieceBuilder band = b.Piece("Band").Point(-20f, 0f, "Bottom", true).Point(20f, 0f, "Right", true).Point(20f, 4f, "Top").Point(-20f, 4f, "Left", true)
                .Place(BodyPart.Torso, 0f, -10f).Stiffen(InterfacingLevel.Firm, 2f);
            PieceBuilder leaf = b.Piece("Leaf").Point(-21f, -5f, "Edge", true).Point(21f, -5f, "Right", true).Point(20f, 0f, "Top").Point(-20f, 0f, "Left", true)
                .Place(BodyPart.Torso, 0f, -10f, 1f).Stiffen(InterfacingLevel.Light, 2f);
            PatternSeam seam = b.SewFolded(band, "Top", leaf, "Top");
            Assert.That(seam.folded, Is.True);
            Assert.That(seam.reversed, Is.False, "a turned piece runs the same way as the edge it turns over");
            ClothesPattern pattern = b.Finish();
            made.Add(pattern);
            var fit = ScriptableObject.CreateInstance<ClothesFit>();
            made.Add(fit);
            fit.pattern = pattern;
            var session = new FitSession { Pattern = pattern, Fit = fit, Body = capsule.Body, PreferCpu = true };
            sessions.Add(session);
            session.Rebuild();
            Assert.That(session.Mesh.foldedStitches.Count, Is.EqualTo(session.Mesh.stitches.Count));
            Assert.That(session.Model.FoldConstraints, Is.GreaterThan(session.Mesh.stitches.Count));
            Assert.That(session.Model.InterfacingConstraints, Is.GreaterThan(0));
            // Laid out the leaf hangs outside the band; after sewing it still does, the seam closed at the top.
            session.Step(150);
            Vector3[] p = session.SyncPositions();
            PatternMesh mesh = session.Mesh;
            float bandTop = float.MinValue; double bandR = 0, leafR = 0; int nb = 0, nl = 0, leafBelow = 0;
            Vector2 c = capsule.Body.Landmarks.torsoCenter;
            float Radial(Vector3 q) => new Vector2(q.x - c.x, q.z - c.y).magnitude;
            for (int v = 0; v < mesh.VertexCount; v++) if (mesh.piece[v] == 0) { bandTop = Mathf.Max(bandTop, p[v].y); bandR += Radial(p[v]); nb++; }
            for (int v = 0; v < mesh.VertexCount; v++) if (mesh.piece[v] == 1) { leafR += Radial(p[v]); nl++; if (p[v].y < bandTop + 0.002f) leafBelow++; }
            Assert.That(session.Measure().maxStitchGapMm, Is.LessThan(2f), session.Measure().ToString());
            Assert.That(leafBelow, Is.GreaterThan(nl * 0.9f), "the leaf stays turned down");
            Assert.That(leafR / nl, Is.GreaterThan(bandR / nb), "outside the band");
        }

        [Test]
        public void PoloShirt_TurnsItsCollarDown_TheForteShirtKeepsAStandCollar()
        {
            // A polo collar falls over: a firm stand with a leaf turned down over it on a folded seam. Its one-piece
            // band collar stood straight up; that shirt is kept as the Forte Shirt.
            ClothesPattern polo = SamplePatterns.Create("Polo Shirt"), forte = SamplePatterns.Create("Forte Shirt");
            made.Add(polo);
            made.Add(forte);
            PatternPiece stand = polo.pieces.Find(p => p.name == "Collar Stand"), leaf = polo.pieces.Find(p => p.name == "Collar");
            Assert.That(stand, Is.Not.Null);
            Assert.That(leaf, Is.Not.Null);
            Assert.That(stand.interfacing, Is.EqualTo(InterfacingLevel.Firm));
            Assert.That(leaf.layer, Is.GreaterThan(stand.layer), "the leaf lies over the stand and the shirt");
            PatternSeam fold = polo.seams.Find(s => s.folded);
            Assert.That(fold, Is.Not.Null);
            Assert.That(new[] { fold.a.pieceId, fold.b.pieceId }, Is.EquivalentTo(new[] { stand.id, leaf.id }));
            // Turned down, the leaf reaches past the neck seam: its points hang 6.5 cm, against a 3 cm stand.
            Assert.That(leaf.Bounds().height, Is.GreaterThan(6f));
            Assert.That(polo.FindProblems(), Is.Empty);

            PatternPiece band = forte.pieces.Find(p => p.name == "Collar");
            Assert.That(band, Is.Not.Null);
            Assert.That(forte.pieces.Find(p => p.name == "Collar Stand"), Is.Null);
            Assert.That(forte.seams.Exists(s => s.folded), Is.False, "nothing is turned over");
            Assert.That(forte.seams.FindAll(s => s.a.pieceId == band.id || s.b.pieceId == band.id).Count, Is.EqualTo(4), "sewn along the four neckline edges");
            Assert.That(forte.FindProblems(), Is.Empty);
            // The same shirt below the collar.
            foreach (string name in new[] { "Front", "Back", "Right Sleeve", "Left Sleeve" })
            {
                Assert.That(polo.pieces.Exists(p => p.name == name) && forte.pieces.Exists(p => p.name == name), Is.True, name);
            }
        }
    }
}
#endif
