#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor.Tests
{
    /// <summary>
    /// Clothes Designer V2 (Plans/ClothesDesignerV2Plan.md): the new samples and their pictures, painted stiffness and
    /// weight, cloth from a body region (unrolled from synthetic surfaces here), the hair plane, and sharp edges.
    /// </summary>
    public sealed class DesignerV2Tests
    {
        private readonly List<Object> made = new List<Object>();

        [TearDown]
        public void Clean()
        {
            foreach (Object o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
        }

        private T Keep<T>(T o) where T : Object { made.Add(o); return o; }

        // ---- Painted stiffness and weight --------------------------------------------------------------

        private static (PatternMesh mesh, List<FabricSettings> fabrics) VestMesh(ClothesPattern p)
        {
            PatternMesh mesh = PatternMesher.Build(p, PatternGeometry.Evaluate(p, null, null, null), 3f);
            var fabrics = new List<FabricSettings>();
            foreach (PatternPiece piece in p.pieces) fabrics.Add(piece.fabric);
            return (mesh, fabrics);
        }

        [Test]
        public void Stiffen_TiesThePaintedCloth_AndFirmsItsStretch()
        {
            ClothesPattern p = Keep(VestPattern.Create());
            foreach (PatternPiece piece in p.pieces) piece.fabric = FabricPresets.Create("Jersey");
            var (mesh, fabrics) = VestMesh(p);
            int n = mesh.VertexCount;
            var stiff = new float[n];
            for (int i = 0; i < n; i++) stiff[i] = 1f;
            ClothModel plain = ClothModel.Build(mesh, fabrics, null, new ClothModelOptions { Pattern = p });
            ClothModel firm = ClothModel.Build(mesh, fabrics, null, new ClothModelOptions { Pattern = p, Stiff = stiff });
            Assert.That(plain.StiffenedConstraints, Is.EqualTo(0));
            Assert.That(firm.StiffenedConstraints, Is.GreaterThan(n), "ties two edges apart, every way");
            float Stretch(ClothModel m) { foreach (ClothConstraint c in m.Constraints) if (c.kind == (int)ConstraintKind.Stretch) return c.compliance; return -1f; }
            Assert.That(Stretch(firm), Is.EqualTo(Stretch(plain) * 0.01f).Within(Stretch(plain) * 0.001f), "two decades firmer");
            Assert.That(FitPaint.StiffTieCompliance(1f), Is.EqualTo(ClothModel.FirmInterfacingCompliance).Within(1e-7f));
            Assert.That(FitPaint.StiffTieCompliance(0.5f), Is.EqualTo(ClothModel.LightInterfacingCompliance).Within(1e-4f));
        }

        // ---- Cloth from a body region ------------------------------------------------------------------

        /// <summary>A surface of rings round the y axis: radius r(t) and height y(t) for t from 0 to 1, faces out.</summary>
        private static RegionPatch Revolve(string name, int around, int rings, System.Func<float, float> radius, System.Func<float, float> height, bool pole)
        {
            var patch = new RegionPatch { Name = name, Part = BodyPart.Torso, Up = Vector3.up, AxisPoint = Vector3.zero, CutSide = Vector3.back, Front = Vector3.forward, Ninety = Vector3.left };
            for (int j = 0; j <= rings; j++)
            {
                float t = j / (float)rings;
                for (int i = 0; i < around; i++)
                {
                    float a = i / (float)around * 2f * Mathf.PI;
                    patch.Positions.Add(new Vector3(Mathf.Cos(a) * radius(t), height(t), Mathf.Sin(a) * radius(t)));
                    patch.Ids.Add(patch.Ids.Count);
                }
            }
            for (int j = 0; j < rings; j++)
            {
                for (int i = 0; i < around; i++)
                {
                    int a = j * around + i, c = j * around + (i + 1) % around, b = a + around, d = c + around;
                    patch.Triangles.AddRange(new[] { a, b, c, c, b, d });
                }
            }
            if (pole)
            {
                int top = patch.Positions.Count;
                patch.Positions.Add(new Vector3(0f, height(1f) + radius(1f) * 0.5f, 0f));
                patch.Ids.Add(top);
                int last = rings * around;
                for (int i = 0; i < around; i++) patch.Triangles.AddRange(new[] { last + i, top, last + (i + 1) % around });
            }
            return patch;
        }

        [Test]
        public void Tube_IsCutOpen_IntoOnePieceSewnToItself()
        {
            RegionPatch tube = Revolve("Tube", 32, 10, t => 0.05f, t => t * 0.2f, false);
            List<FlatPiece> pieces = RegionUnfold.Unfold(tube, out string problem);
            Assert.That(problem, Is.Null);
            Assert.That(pieces.Count, Is.EqualTo(1));
            Assert.That(pieces[0].WentRound, Is.True);
            Assert.That(pieces[0].Distortion, Is.LessThan(0.03f), "a cylinder unrolls almost exactly");
            ClothesPattern pattern = Keep(ScriptableObject.CreateInstance<ClothesPattern>());
            List<PatternPiece> added = RegionPieces.AddToPattern(pattern, pieces, new BodyLandmarks { shoulderTopY = 0.2f }, 0f, "Jersey", "Test Race");
            pattern.Migrate();
            Assert.That(added.Count, Is.EqualTo(1));
            Assert.That(pattern.seams.Count, Is.GreaterThanOrEqualTo(1), "the cut is sewn back together");
            Assert.That(pattern.FindProblems(), Is.Empty);
            // Unrolled, its width is the tube's girth (2 pi r = 31.4 cm).
            Rect bounds = added[0].Bounds();
            Assert.That(Mathf.Max(bounds.width, bounds.height), Is.EqualTo(31.4f).Within(1.5f));
        }

        [Test]
        public void Dome_IsSplitIntoGores_EachFlatEnough()
        {
            RegionPatch dome = Revolve("Dome", 32, 12, t => 0.1f * Mathf.Cos(t * 1.35f), t => 0.1f * Mathf.Sin(t * 1.35f), true);
            List<FlatPiece> pieces = RegionUnfold.Unfold(dome, out _);
            Assert.That(pieces, Is.Not.Null);
            Assert.That(pieces.Count, Is.GreaterThanOrEqualTo(2), "a cap cannot lie flat in one piece");
            foreach (FlatPiece f in pieces) Assert.That(f.Distortion, Is.LessThanOrEqualTo(RegionUnfold.MaxDistortion + 0.02f), f.Name);
            ClothesPattern pattern = Keep(ScriptableObject.CreateInstance<ClothesPattern>());
            RegionPieces.AddToPattern(pattern, pieces, new BodyLandmarks(), 0f, "Cotton");
            pattern.Migrate();
            Assert.That(pattern.FindProblems(), Is.Empty);
            Assert.That(pattern.seams.Count, Is.GreaterThanOrEqualTo(pieces.Count - 1), "the gores are sewn together");
        }

        [Test]
        public void BodyLayout_TakesTheDrawnPieceBackToWhereItWasPainted_OnItsRaceOnly()
        {
            RegionPatch tube = Revolve("Tube", 32, 10, t => 0.05f, t => t * 0.2f, false);
            List<FlatPiece> pieces = RegionUnfold.Unfold(tube, out _);
            ClothesPattern pattern = Keep(ScriptableObject.CreateInstance<ClothesPattern>());
            PatternPiece piece = RegionPieces.AddToPattern(pattern, pieces, new BodyLandmarks(), 0f, "Jersey", "Test Race")[0];
            Assert.That(piece.bodyLayout.Valid, Is.True);
            Assert.That(BodyLayoutMap.For(piece, "Another Race"), Is.Null);
            BodyLayoutMap map = BodyLayoutMap.For(piece, "Test Race");
            Assert.That(map, Is.Not.Null);
            foreach (PatternPoint point in piece.points)
            {
                Vector3 onBody = map.Position(point.position, out Vector3 normal);
                Assert.That(new Vector2(onBody.x, onBody.z).magnitude, Is.EqualTo(0.05f).Within(0.004f), "on the tube");
                Assert.That(Vector3.Dot(normal, new Vector3(onBody.x, 0f, onBody.z).normalized), Is.GreaterThan(0.9f), "facing out");
            }
            // Moved on the canvas, the piece still maps (it follows its anchor point).
            foreach (PatternPoint point in piece.points) point.position += new Vector2(40f, 0f);
            Vector3 moved = BodyLayoutMap.For(piece, "Test Race").Position(piece.points[0].position, out _);
            Assert.That(new Vector2(moved.x, moved.z).magnitude, Is.EqualTo(0.05f).Within(0.004f));
        }

        // ---- Hair plane and sharp edges ----------------------------------------------------------------

        [Test]
        public void HairPlane_FacesIntoTheGarment_AsUmaReadsIt()
        {
            Vector3 inward = new Vector3(0f, 0.3f, 1f).normalized;
            Vector3 u = Vector3.Cross(inward, Vector3.up).normalized * 0.1f;
            Vector3 v = Vector3.Cross(u, inward).normalized * 0.08f;
            Vector3[] c = HairSmoosh.PlaneCorners(new Vector3(0f, 1.7f, 0f), inward, u, v);
            // UMA builds the smoosh plane from corners 0, 2 and 1.
            var plane = new Plane(c[0], c[2], c[1]);
            Assert.That(Vector3.Dot(plane.normal, inward), Is.GreaterThan(0.999f));
            Assert.That(plane.GetDistanceToPoint(new Vector3(0f, 1.7f, 0f) + inward * 0.05f), Is.GreaterThan(0f), "hair inside the hat is on the smooshed side");
        }

        [Test]
        public void SharpFold_SplitsTheSlotAlongIt_SharpSeam_SidesItsCopies()
        {
            ClothesPattern p = Keep(VestPattern.Create());
            PatternPiece front = p.pieces[0];
            // Across the front from side to side, its ends on the outline (as PatternFeatureTests draws it).
            PatternLine fold = PatternEditing.AddLine(front, PatternLineKind.Fold, new Vector2(-26f, 20f), new Vector2(26f, 20f));
            fold.foldAngle = 90f;
            fold.sharp = true;
            p.seams[0].sharp = true;
            Assert.That(p.FindProblems(), Is.Empty);
            PatternMesh mesh = PatternMesher.Build(p, PatternGeometry.Evaluate(p, null, null, null), 3f);
            Assert.That(mesh.creaseSharp.Contains(true), Is.True);
            Assert.That(SharpEdges.Any(p, mesh), Is.True);
            int n = mesh.VertexCount;
            var positions = new Vector3[n];
            for (int i = 0; i < n; i++) positions[i] = new Vector3(mesh.flat[i].x, mesh.flat[i].y, 0f) * 0.01f;
            int[] triangles = mesh.triangles.ToArray();
            IList<Vector2> uv = new List<Vector2>(mesh.uv);
            int[] sourceOf = null;
            int[] sides = SharpEdges.Apply(p, mesh, ref positions, ref triangles, ref uv, ref sourceOf, out int split);
            Assert.That(split, Is.GreaterThan(5), "the fold's points are split");
            Assert.That(positions.Length, Is.EqualTo(n + split));
            Assert.That(sides.Length, Is.EqualTo(positions.Length));
            for (int v = n; v < positions.Length; v++)
            {
                Assert.That(positions[v], Is.EqualTo(positions[sourceOf[v]]), "a copy is at its original's position");
                Assert.That(sides[v], Is.Not.EqualTo(sides[sourceOf[v]]), "and on another side");
            }
            bool seamSided = false;
            for (int i = 0; i < mesh.stitches.Count; i++)
                if (mesh.stitchSeam[i] == 0 && sides[mesh.stitches[i].x] != 0 && sides[mesh.stitches[i].x] != sides[mesh.stitches[i].y]) seamSided = true;
            Assert.That(seamSided, Is.True, "the sharp seam's two copies are on different sides");
        }
    }
}
#endif
