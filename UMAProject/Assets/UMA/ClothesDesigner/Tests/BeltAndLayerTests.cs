#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor.Tests
{
    /// <summary>
    /// A thick elastic band at the waist: pieces baked with a thickness of their own, the Elastic Waist Dress sample, and a
    /// grab limited to one layer (pull the bodice up without moving the band).
    /// </summary>
    public sealed class BeltAndLayerTests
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

        /// <summary>Two band halves sewn end to end (A, B), and a thin piece sewn along A's top (C).</summary>
        private ClothesPattern Bands(float thickA, float thickB)
        {
            var b = new PatternBuilder("Bands", "test");
            PieceBuilder a = b.Piece("A").Point(-10f, 0f, "Bottom", true).Point(10f, 0f, "Right end").Point(10f, 4f, "Top").Point(-10f, 4f, "Left end", true)
                .Place(BodyPart.Torso, 0f, -20f).Thickness(thickA);
            PieceBuilder bb = b.Piece("B").Point(-10f, 0f, "Bottom", true).Point(10f, 0f, "Right end", true).Point(10f, 4f, "Top", true).Point(-10f, 4f, "Left end")
                .Place(BodyPart.Torso, 90f, -20f).Thickness(thickB);
            PieceBuilder c = b.Piece("C").Point(-10f, 0f, "Hem").Point(10f, 0f, "Right side", true).Point(10f, 8f, "Top", true).Point(-10f, 8f, "Left side", true)
                .Place(BodyPart.Torso, 0f, -12f);
            b.Sew(a, "Right end", bb, "Left end");
            b.Sew(a, "Top", c, "Hem");
            ClothesPattern pattern = b.Finish();
            made.Add(pattern);
            return pattern;
        }

        private static PieceThickness.Output BuildThickness(ClothesPattern pattern, out PatternMesh mesh, out Vector3[] positions, out List<Vector3> slot, out List<int> source)
        {
            mesh = PatternMesher.Build(pattern, PatternGeometry.Evaluate(pattern, null, null, null), 2f);
            positions = new Vector3[mesh.VertexCount];
            for (int v = 0; v < positions.Length; v++) positions[v] = new Vector3(mesh.drawn[v].x * 0.01f, mesh.drawn[v].y * 0.01f, 0f);
            int[] triangles = mesh.triangles.ToArray();
            slot = new List<Vector3>(positions);
            var slotTriangles = new List<int>(triangles);
            var uv = new List<Vector2>(mesh.uv);
            source = new List<int>();
            for (int v = 0; v < positions.Length; v++) source.Add(v);
            return PieceThickness.Build(mesh, pattern, positions, triangles, slot, slotTriangles, uv, source);
        }

        [Test]
        public void ThickPiece_IsCopiedItsThicknessOut_AndWalledRound_TheClothItselfUnchanged()
        {
            ClothesPattern pattern = Bands(4f, 0f);
            Assert.That(PieceThickness.Any(pattern), Is.True);
            PieceThickness.Output output = BuildThickness(pattern, out PatternMesh mesh, out Vector3[] positions, out List<Vector3> slot, out List<int> source);
            int aTriangles = 0;
            for (int t = 0; t < mesh.triangles.Count; t += 3) if (mesh.piece[mesh.triangles[t]] == 0) aTriangles++;
            Assert.That(output.shellTriangles, Is.EqualTo(aTriangles), "the thick piece's triangles once more");
            Assert.That(output.wallTriangles, Is.GreaterThan(0));
            Assert.That(output.pieces, Is.EqualTo(new[] { "A" }));
            for (int v = 0; v < positions.Length; v++) Assert.That(slot[v], Is.EqualTo(positions[v]), "the cloth's own vertices stay where they were draped");
            var walls = new HashSet<int>();
            foreach ((int vertex, int side) in output.walls)
            {
                walls.Add(vertex);
                Assert.That(side, Is.EqualTo(PieceThickness.WallSides + 0), "the walls take the piece's side id");
            }
            int copies = 0;
            for (int v = positions.Length; v < slot.Count; v++)
            {
                Assert.That(mesh.piece[source[v]], Is.EqualTo(0), "only the thick piece is copied");
                if (walls.Contains(v)) continue;
                copies++;
                Assert.That((slot[v] - positions[source[v]]).magnitude, Is.EqualTo(0.004f).Within(1e-5f), "4 mm out");
            }
            Assert.That(copies, Is.EqualTo(mesh.pieceCount[0]), "one copy of each of its points");
            Assert.That(PieceThickness.Any(Bands(0f, 0f)), Is.False);
        }

        /// <summary>A loose tube (a front and a back sewn at the sides) with a belt in two halves round its middle, on layer 1 and sewn to nothing else.</summary>
        private FitSession BeltOnTube(CapsuleBodyFixture capsule, bool cpu)
        {
            var b = new PatternBuilder("Belted Tube", "test");
            PieceBuilder Panel(string name, float angle) => b.Piece(name).Point(-30f, 0f, "Bottom", true).Point(30f, 0f, "Right").Point(30f, 40f, "Top", true).Point(-30f, 40f, "Left")
                .Place(BodyPart.Torso, angle, -20f);
            PieceBuilder front = Panel("Front", 0f), back = Panel("Back", 180f);
            b.Sew(front, "Right", back, "Left");
            b.Sew(front, "Left", back, "Right");
            PieceBuilder Belt(string name, float angle) => b.Piece(name).Point(-22.5f, 0f, "Bottom", true).Point(22.5f, 0f, "Right end").Point(22.5f, 5f, "Top", true).Point(-22.5f, 5f, "Left end")
                .Place(BodyPart.Torso, angle, -37f, 0.5f).Layer(1);
            PieceBuilder beltFront = Belt("Front Belt", 0f), beltBack = Belt("Back Belt", 180f);
            b.Sew(beltFront, "Right end", beltBack, "Left end");
            b.Sew(beltFront, "Left end", beltBack, "Right end");
            ClothesPattern pattern = b.Finish();
            made.Add(pattern);
            var fit = ScriptableObject.CreateInstance<ClothesFit>();
            made.Add(fit);
            fit.pattern = pattern;
            var session = new FitSession { Pattern = pattern, Fit = fit, Body = capsule.Body, PreferCpu = cpu };
            sessions.Add(session);
            session.Rebuild();
            return session;
        }

        private static (float mean, float max) Gaps(FitSession session, ConstraintKind kind)
        {
            Vector3[] x = session.SyncPositions();
            double sum = 0; float max = 0f; int n = 0;
            foreach (ClothConstraint c in session.Model.Constraints)
            {
                if (c.kind != (int)kind) continue;
                float d = Vector3.Distance(x[c.a], x[c.b]);
                sum += d; max = Mathf.Max(max, d); n++;
            }
            return (n > 0 ? (float)(sum / n) : 0f, max);
        }

        [Test]
        public void FreeBelt_IsLaidOutsideTheCloth_ItsSeamsCloseLate_AndGravityWaitsForThem()
        {
            using var capsule = new CapsuleBodyFixture();
            FitSession session = BeltOnTube(capsule, true);
            Assert.That(session.HasLateSeams, Is.True);
            Assert.That(session.Model.LateStitchCount, Is.GreaterThan(0));
            Assert.That(session.GravityStart, Is.EqualTo(FitSession.SewSeconds + FitSession.LateSewSeconds).Within(1e-4f));
            // Laid out, the belt is outside the tube at its height.
            Vector3[] laid = session.Arranged.positions;
            Vector2 c = capsule.Body.Landmarks.torsoCenter;
            float Radius(Vector3 q) => new Vector2(q.x - c.x, q.z - c.y).magnitude;
            float beltLow = float.MaxValue, beltHigh = float.MinValue, beltInner = float.MaxValue, tubeOuter = 0f;
            for (int v = 0; v < laid.Length; v++)
                if (session.Model.Free[v]) { beltLow = Mathf.Min(beltLow, laid[v].y); beltHigh = Mathf.Max(beltHigh, laid[v].y); beltInner = Mathf.Min(beltInner, Radius(laid[v])); }
            for (int v = 0; v < laid.Length; v++)
                if (!session.Model.Free[v] && laid[v].y >= beltLow - 0.01f && laid[v].y <= beltHigh + 0.01f) tubeOuter = Mathf.Max(tubeOuter, Radius(laid[v]));
            Assert.That(beltInner, Is.GreaterThan(tubeOuter), "the belt starts outside the cloth under it");
            // The tube sews; the belt's own seams stay open. (One frame more: 48 sixtieths add up to just under 0.8 s.)
            session.Step(Mathf.CeilToInt(FitSession.SewSeconds * 60f) + 1);
            Assert.That(session.Sewn, Is.True);
            Assert.That(session.AllSewn, Is.False);
            Assert.That(session.GravityScale, Is.EqualTo(0f));
            Assert.That(Gaps(session, ConstraintKind.Stitch).max * 1000f, Is.LessThan(3f), "the tube is sewn");
            Assert.That(Gaps(session, ConstraintKind.LateStitch).mean * 100f, Is.GreaterThan(2f), "the belt's seams are still open");
            // Then the belt's seams close, before gravity comes in.
            session.Step(Mathf.CeilToInt(FitSession.LateSewSeconds * 60f) + 10);
            Assert.That(session.AllSewn, Is.True);
            Assert.That(Gaps(session, ConstraintKind.LateStitch).max * 1000f, Is.LessThan(5f), "the belt is closed round the tube");
        }

        /// <summary>
        /// Drapes the belted tube (sewn, the belt tightened, then a second of gravity) and returns how many of the tube's
        /// points at the belt's height there are and how many of them end up more than 3 mm outside the belt, and the
        /// furthest out.
        /// </summary>
        private (int under, int over, float worstMm) DrapedThroughTheBelt(CapsuleBodyFixture capsule, bool cpu, bool oneWay)
        {
            bool was = ClothSolverShared.OneWayLayers;
            ClothSolverShared.OneWayLayers = oneWay;
            try
            {
                FitSession session = BeltOnTube(capsule, cpu);
                Assert.That(session.Solver.IsGpu, Is.EqualTo(!cpu));
                session.Step(Mathf.CeilToInt(session.GravityStart * 60f) + 60);
                Assert.That(session.AllSewn, Is.True);
                Vector3[] x = session.SyncPositions();
                bool[] free = session.Model.Free;
                Vector2 c = capsule.Body.Landmarks.torsoCenter;
                float Radius(Vector3 q) => new Vector2(q.x - c.x, q.z - c.y).magnitude;
                float low = float.MaxValue, high = float.MinValue;
                for (int v = 0; v < x.Length; v++) if (free[v]) { low = Mathf.Min(low, x[v].y); high = Mathf.Max(high, x[v].y); }
                int under = 0, over = 0;
                float worst = 0f;
                for (int v = 0; v < x.Length; v++)
                {
                    if (free[v] || x[v].y <= low + 0.005f || x[v].y >= high - 0.005f) continue;
                    under++;
                    // Over the belt: further from the body's axis than the belt's nearest point (2 cm apart at most, so
                    // within a fraction of a millimetre of the belt's own radius there).
                    int nearest = -1;
                    float best = float.MaxValue;
                    for (int b = 0; b < x.Length; b++) if (free[b]) { float d = (x[b] - x[v]).sqrMagnitude; if (d < best) { best = d; nearest = b; } }
                    float outside = Radius(x[v]) - Radius(x[nearest]);
                    if (outside > 0.003f) over++;
                    worst = Mathf.Max(worst, outside * 1000f);
                }
                return (under, over, worst);
            }
            finally { ClothSolverShared.OneWayLayers = was; }
        }

        /// <summary>
        /// The one-way layer pass (ClothSolverShared.OneWayLayers): a belt on a higher layer, tightened round a loose tube,
        /// keeps the gathered tube under it. Without the pass, soft cloth contact lets folds of the tube through the belt
        /// here (measured: 12 to 18 points, up to 42 mm out, and the belt slid); the second check keeps this scenario one
        /// that tests the pass.
        /// </summary>
        private void AssertTheBeltKeepsTheTubeUnderIt(bool cpu)
        {
            using var capsule = new CapsuleBodyFixture();
            (int under, int over, float worst) = DrapedThroughTheBelt(capsule, cpu, true);
            (int underOff, int overOff, float worstOff) = DrapedThroughTheBelt(capsule, cpu, false);
            string numbers = $"with the pass {over} of {under} points over the belt (worst {worst:F1} mm); without it {overOff} of {underOff} (worst {worstOff:F1} mm)";
            Assert.That(under, Is.GreaterThan(20), numbers);
            Assert.That(over, Is.LessThanOrEqualTo(Mathf.Max(2, under / 20)), "the belt keeps the tube under it; " + numbers);
            Assert.That(worst, Is.LessThan(10f), numbers);
            Assert.That(overOff, Is.GreaterThanOrEqualTo(5), "without the pass the tube gets through the belt here; " + numbers);
        }

        [Test]
        public void OneWayLayers_KeepTheClothUnderAHigherLayerUnderIt_Cpu() => AssertTheBeltKeepsTheTubeUnderIt(true);
    }
}
#endif
