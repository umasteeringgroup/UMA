#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor.Tests
{
    /// <summary>The Pattern Canvas's editing aids: axis lock, snapping, mirror partners, and duplicating what is selected.</summary>
    public sealed class CanvasEditingTests
    {
        /// <summary>A bodice-like piece symmetric about x = 20: hem, right side, right shoulder to the neck point, left shoulder, left side.</summary>
        private static PatternPiece Bodice()
        {
            var piece = new PatternPiece { id = ClothesPattern.NewId(), name = "Front" };
            foreach (Vector2 p in new[] { new Vector2(0f, 0f), new Vector2(40f, 0f), new Vector2(40f, 50f), new Vector2(20f, 60f), new Vector2(0f, 50f) })
            {
                piece.points.Add(new PatternPoint { id = ClothesPattern.NewId(), position = p });
                piece.edges.Add(new PatternEdge { id = ClothesPattern.NewId() });
            }
            return piece;
        }

        [Test]
        public void Snap_LinesAMovingPointUpWithTheNearestTargets_AcrossAndInHeight_WithGuides()
        {
            var moving = new List<Vector2> { new Vector2(0f, 0f), new Vector2(5f, 0f) };
            var targets = new List<Vector2> { new Vector2(10.48f, 50f), new Vector2(40f, 5.2f), new Vector2(15.45f, 80f) };
            var guides = new List<CanvasSnapGuide>();
            Vector2 snapped = CanvasSnapping.Snap(new Vector2(10f, 5f), moving, targets, 0.5f, CanvasMoveAxis.Free, guides);
            // Across: the second moving point (15) is 0.45 from 15.45, nearer than the first (10) is to 10.48; in height 5 to 5.2.
            Assert.That(snapped.x, Is.EqualTo(10.45f).Within(1e-4f));
            Assert.That(snapped.y, Is.EqualTo(5.2f).Within(1e-4f));
            Assert.That(guides.Count, Is.EqualTo(2));
            Assert.That(guides.Exists(g => g.vertical && Mathf.Abs(g.moving.x - 15.45f) < 1e-4f && g.target == targets[2]), Is.True, "A vertical guide where it lined up across.");
            Assert.That(guides.Exists(g => !g.vertical && Mathf.Abs(g.moving.y - 5.2f) < 1e-4f && g.target == targets[1]), Is.True);

            Vector2 across = CanvasSnapping.Snap(new Vector2(10f, 0f), moving, targets, 0.5f, CanvasMoveAxis.Horizontal, guides);
            Assert.That(across.y, Is.EqualTo(0f), "Kept to across: never snapped up or down.");
            Assert.That(guides.TrueForAll(g => g.vertical), Is.True);
            Assert.That(CanvasSnapping.Snap(new Vector2(20f, 20f), moving, targets, 0.5f, CanvasMoveAxis.Free, guides), Is.EqualTo(new Vector2(20f, 20f)), "Out of reach: unchanged.");
            Assert.That(guides, Is.Empty);
        }

        [Test]
        public void DuplicateDart_BesideIt_OrMirroredAcrossThePiecesMiddle()
        {
            PatternPiece piece = Bodice();
            PatternDart diamond = PatternEditing.AddDoubleDart(piece, new Vector2(12f, 25f));
            diamond.widthCm = 3f;
            Vector2 tip = diamond.tip, tip2 = diamond.tip2;
            PatternDart beside = PatternEditing.DuplicateDart(piece, diamond, null);
            Assert.That(beside.id, Is.Not.EqualTo(diamond.id));
            Assert.That(beside.tip, Is.EqualTo(tip + new Vector2(5f, 0f)), "Its width and 2 cm across.");
            Assert.That(beside.tip2, Is.EqualTo(tip2 + new Vector2(5f, 0f)));
            PatternDart mirrored = PatternEditing.DuplicateDart(piece, diamond, 20f);
            Assert.That(mirrored.tip, Is.EqualTo(new Vector2(40f - tip.x, tip.y)));
            Assert.That(piece.darts.Count, Is.EqualTo(3));

            PatternDart side = PatternEditing.AddEdgeDart(piece, 1, 0.3f);
            PatternDart along = PatternEditing.DuplicateDart(piece, side, null);
            Assert.That(along.edgeId, Is.EqualTo(side.edgeId));
            Assert.That(along.position, Is.GreaterThan(side.position), "Further along its edge.");
            PatternDart across = PatternEditing.DuplicateDart(piece, side, 20f);
            Assert.That(across.edgeId, Is.EqualTo(piece.edges[4].id), "On the mirror edge.");
            Assert.That(across.position, Is.EqualTo(1f - side.position).Within(1e-5f));
            Assert.That(across.tip, Is.EqualTo(PatternEditing.Mirror(side.tip, 20f)));
        }
    }
}
#endif
