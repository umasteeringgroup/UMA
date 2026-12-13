#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor.Tests
{
    /// <summary>Repack UVs: outlines and boxes packed, turns, Texture Detail and mirrors sharing an island.</summary>
    public sealed class UvPackingTests
    {
        private static PatternMesh Mesh(ClothesPattern pattern) =>
            PatternMesher.Build(pattern, PatternGeometry.Evaluate(pattern, null, null, null), 2f);

        [Test]
        public void Repack_EverySample_FitsWithNoOverlapsAndCoversAtLeastAThird()
        {
            float total = 0f;
            foreach (var sample in SamplePatterns.All)
            {
                ClothesPattern pattern = sample.make();
                try
                {
                    UvLayout.Repack(pattern, out float coverage);
                    Assert.That(UvLayout.FindProblems(pattern, Mesh(pattern)), Is.Empty, sample.name);
                    Assert.That(coverage, Is.GreaterThan(0.4f), sample.name);
                    total += coverage;
                }
                finally { Object.DestroyImmediate(pattern); }
            }
            // Measured 63% over the 20 samples (54% with shelf packing by bounding box).
            Assert.That(total / SamplePatterns.All.Length, Is.GreaterThan(0.58f));
        }

        [Test]
        public void Repack_WithTurns_OnlyTurnsByQuarters()
        {
            ClothesPattern pattern = SamplePatterns.All[0].make();
            try
            {
                UvLayout.Repack(pattern);
                foreach (PatternPiece piece in pattern.pieces)
                {
                    float turn = Mathf.Repeat(piece.uvIsland.rotation + piece.grainAngle, 360f);
                    float off = Mathf.Abs(Mathf.DeltaAngle(turn, Mathf.Round(turn / 90f) * 90f));
                    Assert.That(off, Is.LessThan(0.01f), piece.name);
                }
            }
            finally { Object.DestroyImmediate(pattern); }
        }

        [Test]
        public void Repack_SharingMirrors_GivesALinkedMirrorItsOriginalsTexels()
        {
            ClothesPattern pattern = VestPattern.Create();
            try
            {
                PatternPiece source = pattern.pieces[0];
                PatternPiece copy = PatternEditing.MirrorCopy(source, "Mirror");
                copy.mirrorLinked = true;
                foreach (PatternPoint p in copy.points) p.position += new Vector2(120f, 0f);
                pattern.pieces.Add(copy);

                pattern.uvLayout.shareMirrors = false;
                UvLayout.Repack(pattern);
                Assert.That(copy.uvIsland.sharesWith, Is.Null.Or.Empty);
                Assert.That(UvLayout.FindProblems(pattern, Mesh(pattern)), Is.Empty);

                pattern.uvLayout.shareMirrors = true;
                UvLayout.Repack(pattern);
                Assert.That(copy.uvIsland.sharesWith, Is.EqualTo(source.id));
                int n = source.points.Count, copyIndex = pattern.pieces.IndexOf(copy);
                for (int k = 0; k < n; k++)
                {
                    Vector2 mirrored = UvLayout.ToUV(pattern, copyIndex, copy.points[k].position);
                    Vector2 original = UvLayout.ToUV(pattern, 0, source.points[(n - k) % n].position);
                    Assert.That((mirrored - original).magnitude, Is.LessThan(1e-4f), "corner " + k);
                }
                Assert.That(UvLayout.FindProblems(pattern, Mesh(pattern)), Is.Empty);
            }
            finally { Object.DestroyImmediate(pattern); }
        }

        private static Vector2[] CornerUVs(ClothesPattern pattern, int piece)
        {
            var uvs = new Vector2[pattern.pieces[piece].points.Count];
            for (int k = 0; k < uvs.Length; k++) uvs[k] = UvLayout.ToUV(pattern, piece, pattern.pieces[piece].points[k].position);
            return uvs;
        }

        private static void AssertSame(Vector2[] before, Vector2[] after, string what)
        {
            for (int k = 0; k < before.Length; k++) Assert.That((after[k] - before[k]).magnitude, Is.LessThan(1e-5f), what + ", corner " + k);
        }

        [Test]
        public void MovePiece_KeepsItsPlaceInTheTexture_AndTheOtherPieces()
        {
            // Measured 2026-12-07: a piece moved on the canvas took its UVs with it (a point's UV is worked out from where
            // it is drawn), so a pattern with a moved piece reported "leaves the texture" until Repack UVs.
            ClothesPattern pattern = VestPattern.Create();
            try
            {
                // Off the grain, so the island is turned in the texture.
                pattern.pieces[0].grainAngle = 30f;
                UvLayout.Repack(pattern);
                Assert.That(UvLayout.FindProblems(pattern, Mesh(pattern)), Is.Empty);
                Vector2[] moved = CornerUVs(pattern, 0), other = CornerUVs(pattern, 1);
                Rect reserved = pattern.pieces[0].uvIsland.reserved;
                Vector2 corner = pattern.pieces[0].points[0].position;

                PatternEditing.MovePiece(pattern, pattern.pieces[0], new Vector2(-73.5f, 41.25f));

                Assert.That((pattern.pieces[0].points[0].position - corner - new Vector2(-73.5f, 41.25f)).magnitude, Is.LessThan(1e-4f));
                AssertSame(moved, CornerUVs(pattern, 0), "the moved piece");
                AssertSame(other, CornerUVs(pattern, 1), "the other piece");
                Assert.That(pattern.pieces[0].uvIsland.reserved, Is.EqualTo(reserved));
                Assert.That(UvLayout.FindProblems(pattern, Mesh(pattern)), Is.Empty);
            }
            finally { Object.DestroyImmediate(pattern); }
        }

        [Test]
        public void MovePiece_AMirrorSharingAnIsland_KeepsItsOriginalsTexels_WhicheverIsMoved()
        {
            ClothesPattern pattern = VestPattern.Create();
            try
            {
                PatternPiece source = pattern.pieces[0];
                PatternPiece copy = PatternEditing.MirrorCopy(source, "Mirror");
                copy.mirrorLinked = true;
                foreach (PatternPoint p in copy.points) p.position += new Vector2(120f, 0f);
                pattern.pieces.Add(copy);
                pattern.uvLayout.shareMirrors = true;
                UvLayout.Repack(pattern);
                int copyIndex = pattern.pieces.IndexOf(copy);
                Assert.That(copy.uvIsland.sharesWith, Is.EqualTo(source.id));
                Vector2[] original = CornerUVs(pattern, 0), mirrored = CornerUVs(pattern, copyIndex);

                // The mirror moved: it still maps to the same points of its original.
                PatternEditing.MovePiece(pattern, copy, new Vector2(18f, -7f));
                AssertSame(mirrored, CornerUVs(pattern, copyIndex), "the mirror, moved");
                AssertSame(original, CornerUVs(pattern, 0), "the original, its mirror moved");

                // The original moved: its texels stay, and the mirror, which stays where it lies, keeps them too.
                Vector2 copyCorner = copy.points[0].position;
                PatternEditing.MovePiece(pattern, source, new Vector2(-40f, 25f));
                PatternEditing.UpdateLinkedMirrors(pattern);
                Assert.That((copy.points[0].position - copyCorner).magnitude, Is.LessThan(1e-4f), "the mirror stays where it lies");
                AssertSame(original, CornerUVs(pattern, 0), "the original, moved");
                AssertSame(mirrored, CornerUVs(pattern, copyIndex), "the mirror, its original moved");
                Assert.That(UvLayout.FindProblems(pattern, Mesh(pattern)), Is.Empty);
            }
            finally { Object.DestroyImmediate(pattern); }
        }

        [Test]
        public void ALinkedMirrorSharingAnIsland_KeepsItsOriginalsTexels_WhenTheOriginalIsReshaped()
        {
            // Before 2026-12-07 the mirror's tie to its original was only worked out by Repack UVs: after the original's
            // outline changed its width, the mirror's texture had slid by half the change.
            ClothesPattern pattern = VestPattern.Create();
            try
            {
                PatternPiece source = pattern.pieces[0];
                PatternPiece copy = PatternEditing.MirrorCopy(source, "Mirror");
                copy.mirrorLinked = true;
                foreach (PatternPoint p in copy.points) p.position += new Vector2(120f, 0f);
                pattern.pieces.Add(copy);
                pattern.uvLayout.shareMirrors = true;
                UvLayout.Repack(pattern);
                int copyIndex = pattern.pieces.IndexOf(copy);
                Assert.That(copy.uvIsland.sharesWith, Is.EqualTo(source.id));

                // One side of the original brought in by 6 cm and its hem raised by 4: narrower and shorter, off centre.
                Rect bounds = source.Bounds();
                foreach (PatternPoint p in source.points)
                {
                    if (Mathf.Abs(p.position.x - bounds.xMin) < 0.01f) p.position.x += 6f;
                    if (Mathf.Abs(p.position.y - bounds.yMin) < 0.01f) p.position.y += 4f;
                }
                Assert.That(PatternEditing.UpdateLinkedMirrors(pattern), Is.EqualTo(1));

                int n = source.points.Count;
                Assert.That(copy.points.Count, Is.EqualTo(n));
                for (int k = 0; k < n; k++)
                {
                    Vector2 mirrored = UvLayout.ToUV(pattern, copyIndex, copy.points[k].position);
                    Vector2 original = UvLayout.ToUV(pattern, 0, source.points[(n - k) % n].position);
                    Assert.That((mirrored - original).magnitude, Is.LessThan(1e-4f), "corner " + k);
                }
            }
            finally { Object.DestroyImmediate(pattern); }
        }

        [Test]
        public void TurnPiece_TurnsThePieceAndWhatIsOnIt_KeepsItsTexels_AndFourTurnsGiveItBack()
        {
            ClothesPattern pattern = VestPattern.Create();
            ClothesFit fit = ScriptableObject.CreateInstance<ClothesFit>();
            try
            {
                PatternPiece piece = pattern.pieces[0];
                piece.grainAngle = 30f;
                UvLayout.Repack(pattern);
                Assert.That(UvLayout.FindProblems(pattern, Mesh(pattern)), Is.Empty);
                Rect bounds = piece.Bounds();
                Vector2 pivot = bounds.center;
                fit.pins.Add(new ClothPin { pieceId = piece.id, flatPosition = pivot + new Vector2(5f, 2f) });
                fit.pins.Add(new ClothPin { pieceId = pattern.pieces[1].id, flatPosition = new Vector2(1f, 2f) });
                Vector2[] uvs = CornerUVs(pattern, 0), other = CornerUVs(pattern, 1);
                var corners = new Vector2[piece.points.Count];
                for (int k = 0; k < corners.Length; k++) corners[k] = piece.points[k].position;
                // A curved edge (an armhole): the middle of its curve turns with the piece.
                int curved = piece.edges.FindIndex(e => e.handleA != Vector2.zero || e.handleB != Vector2.zero);
                Assert.That(curved, Is.GreaterThanOrEqualTo(0));
                Vector2 middle = new PatternGeometry.EdgeCurve(piece, curved, PieceScale.Identity).At(0.5f);
                float area = PatternGeometry.SignedArea(PatternGeometry.SampleOutline(piece, 0.5f, null));

                Assert.That(PatternEditing.TurnPiece(pattern, piece, 1, fit), Is.True);

                // Counter-clockwise by a quarter: (x, y) from the middle becomes (-y, x).
                for (int k = 0; k < corners.Length; k++)
                {
                    Vector2 d = corners[k] - pivot;
                    Assert.That((piece.points[k].position - (pivot + new Vector2(-d.y, d.x))).magnitude, Is.LessThan(1e-4f), "corner " + k);
                }
                Vector2 m = middle - pivot;
                Assert.That((new PatternGeometry.EdgeCurve(piece, curved, PieceScale.Identity).At(0.5f) - (pivot + new Vector2(-m.y, m.x))).magnitude, Is.LessThan(1e-3f));
                Assert.That(piece.Bounds().width, Is.EqualTo(bounds.height).Within(1e-3f));
                Assert.That(PatternGeometry.SignedArea(PatternGeometry.SampleOutline(piece, 0.5f, null)), Is.EqualTo(area).Within(Mathf.Abs(area) * 1e-4f), "the outline keeps its winding");
                Assert.That(piece.grainAngle, Is.EqualTo(120f).Within(1e-4f));
                Assert.That((fit.pins[0].flatPosition - (pivot + new Vector2(-2f, 5f))).magnitude, Is.LessThan(1e-4f));
                Assert.That(fit.pins[1].flatPosition, Is.EqualTo(new Vector2(1f, 2f)));
                AssertSame(uvs, CornerUVs(pattern, 0), "the turned piece");
                AssertSame(other, CornerUVs(pattern, 1), "the other piece");
                Assert.That(pattern.FindProblems(), Is.Empty);
                Assert.That(UvLayout.FindProblems(pattern, Mesh(pattern)), Is.Empty);

                Assert.That(PatternEditing.TurnPiece(pattern, piece, -1, fit), Is.True);
                Assert.That(PatternEditing.TurnPiece(pattern, piece, 2, fit), Is.True);
                Assert.That(PatternEditing.TurnPiece(pattern, piece, 2, fit), Is.True);
                for (int k = 0; k < corners.Length; k++) Assert.That((piece.points[k].position - corners[k]).magnitude, Is.LessThan(1e-3f), "corner " + k + " back");
                Assert.That(piece.grainAngle, Is.EqualTo(30f).Within(1e-3f));
                AssertSame(uvs, CornerUVs(pattern, 0), "the piece, turned all the way round");

                piece.mirrorLinked = true;
                Assert.That(PatternEditing.TurnPiece(pattern, piece, 1, fit), Is.False, "a linked mirror follows its original");
            }
            finally { Object.DestroyImmediate(pattern); Object.DestroyImmediate(fit); }
        }

        [Test]
        public void MovePiece_TakesTheFitsPinsAndPaintOnThePiece_AndLeavesTheOthers()
        {
            ClothesPattern pattern = VestPattern.Create();
            ClothesFit fit = ScriptableObject.CreateInstance<ClothesFit>();
            try
            {
                string moved = pattern.pieces[0].id, other = pattern.pieces[1].id;
                fit.pins.Add(new ClothPin { pieceId = moved, flatPosition = new Vector2(3f, 40f) });
                fit.pins.Add(new ClothPin { pieceId = other, flatPosition = new Vector2(3f, 40f) });
                fit.paint.Add(new FitPaintPoint { pieceId = moved, flatPosition = new Vector2(-5f, 12f) });
                fit.paint.Add(new FitPaintPoint { pieceId = other, flatPosition = new Vector2(-5f, 12f) });

                PatternEditing.MovePiece(pattern, pattern.pieces[0], new Vector2(60f, -15f), fit);

                Assert.That(fit.pins[0].flatPosition, Is.EqualTo(new Vector2(63f, 25f)));
                Assert.That(fit.pins[1].flatPosition, Is.EqualTo(new Vector2(3f, 40f)));
                Assert.That(fit.paint[0].flatPosition, Is.EqualTo(new Vector2(55f, -3f)));
                Assert.That(fit.paint[1].flatPosition, Is.EqualTo(new Vector2(-5f, 12f)));
            }
            finally { Object.DestroyImmediate(pattern); Object.DestroyImmediate(fit); }
        }
    }
}
#endif
