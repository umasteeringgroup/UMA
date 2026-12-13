#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor.Tests
{
    /// <summary>Fabric per piece (presets, the solver model, taking up a change without losing the drape) and placing pieces round the body.</summary>
    public sealed class FabricAndPlacementTests
    {
        private CapsuleBodyFixture capsule;
        private readonly List<Object> made = new List<Object>();
        private readonly List<System.IDisposable> disposables = new List<System.IDisposable>();

        [SetUp]
        public void Make() => capsule = new CapsuleBodyFixture();

        [TearDown]
        public void Clean()
        {
            foreach (System.IDisposable d in disposables) d.Dispose();
            disposables.Clear();
            foreach (Object o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
            capsule.Dispose();
        }

        private FitSession Vest(bool cpu, System.Action<ClothesPattern> change = null)
        {
            ClothesPattern pattern = VestPattern.Create();
            change?.Invoke(pattern);
            ClothesFit fit = ScriptableObject.CreateInstance<ClothesFit>();
            made.Add(pattern); made.Add(fit);
            fit.pattern = pattern;
            fit.overrideMeshLevel = true;
            fit.meshLevel = MeshLevel.Draft;
            var session = new FitSession { Pattern = pattern, Fit = fit, Body = capsule.Body, PreferCpu = cpu };
            disposables.Add(session);
            session.Rebuild();
            Assert.That(session.HasCloth, Is.True, string.Join(" ", session.Messages));
            return session;
        }

        // ---- The solver model ----

        [Test]
        public void Model_TakesEachPiecesOwnFabric()
        {
            FitSession session = Vest(true, p =>
            {
                p.pieces[0].fabric = FabricPresets.Create("Elastic");
                p.pieces[1].fabric = FabricPresets.Create("Denim");
            });
            PatternMesh mesh = session.Mesh;
            ClothModel model = session.Model;
            FabricSettings elastic = FabricPresets.Create("Elastic"), denim = FabricPresets.Create("Denim");
            int checkedConstraints = 0;
            foreach (ClothConstraint c in model.Constraints)
            {
                if (c.kind == (int)ConstraintKind.Stitch) { Assert.That(c.compliance, Is.EqualTo(0f)); continue; }
                Assert.That(mesh.piece[c.a], Is.EqualTo(mesh.piece[c.b]), "Stretch and bend stay inside a piece.");
                FabricSettings f = mesh.piece[c.a] == 0 ? elastic : denim;
                Assert.That(c.compliance, Is.EqualTo(c.kind == (int)ConstraintKind.Stretch ? f.stretchCompliance : Mathf.Max(f.bendCompliance, ClothModel.BendFloor(mesh.edgeLengthCm))));
                checkedConstraints++;
            }
            Assert.That(checkedConstraints, Is.GreaterThan(100));
            double massFront = 0, massBack = 0;
            for (int v = 0; v < model.ParticleCount; v++)
            {
                Assert.That(model.Friction[v], Is.EqualTo(mesh.piece[v] == 0 ? elastic.friction : denim.friction));
                if (mesh.piece[v] == 0) massFront += 1.0 / model.InverseMass[v]; else massBack += 1.0 / model.InverseMass[v];
            }
            // The two panels are nearly the same area; their masses follow their weights (0.3 and 0.45 kg/m²).
            Assert.That(massBack / massFront, Is.EqualTo(denim.density / elastic.density).Within(0.15));
        }

        [Test]
        public void ApplyFabric_KeepsTheDrape()
        {
            FitSession session = Vest(true);
            session.Step(120);
            Vector3[] before = (Vector3[])session.SyncPositions().Clone();
            float time = session.SimTime;
            foreach (PatternPiece piece in session.Pattern.pieces) piece.fabric = FabricPresets.Create("Silk");
            session.ApplyFabric();
            Vector3[] after = session.SyncPositions();
            for (int i = 0; i < before.Length; i++) Assert.That(after[i], Is.EqualTo(before[i]));
            Assert.That(session.SimTime, Is.EqualTo(time));
            float silkBend = FabricPresets.Create("Silk").bendCompliance;
            Assert.That(System.Array.Exists(session.Model.Constraints, c => c.kind == (int)ConstraintKind.Bend && c.compliance == silkBend), Is.True, "The model has the new fabric.");
            Assert.That(System.Array.Exists(session.Model.Constraints, c => c.kind == (int)ConstraintKind.Bend && c.compliance == 2e-5f), Is.False, "No cotton left.");
        }

        // ---- Placement ----

        [Test]
        public void Placement_Distance_MovesOnlyThatPieceOut()
        {
            FitSession near = Vest(true);
            FitSession far = Vest(true, p => p.pieces[0].placement.distanceCm = 5f);
            Vector3[] a = near.Arranged.positions, b = far.Arranged.positions;
            double frontOut = 0, backOut = 0; int front = 0, back = 0;
            for (int v = 0; v < a.Length; v++)
            {
                float ra = new Vector2(a[v].x, a[v].z).magnitude, rb = new Vector2(b[v].x, b[v].z).magnitude;
                if (near.Mesh.piece[v] == 0) { frontOut += rb - ra; front++; } else { backOut += rb - ra; back++; }
            }
            // The layout moves every piece out together when any point would start in the body, so the
            // shared gap may differ between the two; the front moves 5 cm more than that.
            double shared = far.Arranged.gap - near.Arranged.gap;
            Assert.That(frontOut / front, Is.EqualTo(0.05 + shared).Within(0.005), "The front starts 5 cm farther out than the rest.");
            Assert.That(backOut / back, Is.EqualTo(shared).Within(0.002), "The back only moves with the shared gap.");
        }

        [Test]
        public void Placement_IsPartOfTheRevision_ButFabricIsNot()
        {
            ClothesPattern pattern = VestPattern.Create();
            made.Add(pattern);
            string revision = pattern.ComputeRevision();
            pattern.pieces[0].fabric = FabricPresets.Create("Silk");
            Assert.That(pattern.ComputeRevision(), Is.EqualTo(revision), "A new fabric keeps a kept drape usable.");
            pattern.pieces[0].placement.distanceCm = 2f;
            Assert.That(pattern.ComputeRevision(), Is.Not.EqualTo(revision), "A new placement makes a kept drape out of date.");
        }
    }
}
#endif
