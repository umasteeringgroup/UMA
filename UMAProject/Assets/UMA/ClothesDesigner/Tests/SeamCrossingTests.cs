#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor.Tests
{
    /// <summary>
    /// A closing seam must not drag a sewn point through the body (ClothSolverShared.FollowCrossings). Body collision only
    /// acts within the collision range (clearance + 2 cm), so a point a stitch pulled deeper than that in one substep used
    /// to stay in the body: the Hoodie's armpit corner over a worn T-shirt ended 38 mm inside the arm.
    /// </summary>
    public sealed class SeamCrossingTests
    {
        private CapsuleBodyFixture capsule;
        private readonly List<System.IDisposable> disposables = new List<System.IDisposable>();
        private bool followWas;
        private int singleGroupWas;

        private const float Clearance = 0.006f;
        private const float Y = 1.15f;
        /// <summary>
        /// The sewn points start this far round the capsule from its front, one either side: the seam's straight line runs
        /// 9 cm inside. Not quite opposite, so one body triangle is nearest its middle (an exact tie would leave the choice
        /// to rounding, which differs between the solvers).
        /// </summary>
        private const float LeftDegrees = 70f, RightDegrees = 64f;

        [SetUp]
        public void Make()
        {
            capsule = new CapsuleBodyFixture();
            followWas = ClothSolverShared.FollowCrossings;
            singleGroupWas = ClothSolverGpu.SingleGroupMaxParticles;
        }

        [TearDown]
        public void Clean()
        {
            ClothSolverShared.FollowCrossings = followWas;
            ClothSolverGpu.SingleGroupMaxParticles = singleGroupWas;
            foreach (System.IDisposable d in disposables) d.Dispose();
            disposables.Clear();
            capsule.Dispose();
        }

        private static SimParams Params() => new SimParams
        {
            frameTime = 1f / 60f,
            substeps = 12,
            gravity = Vector3.zero,
            gravityScale = 0f,
            damping = 1f,
            clearance = Clearance,
            // The seam closes at once: its stitch pulls both points to the middle of the straight line in one substep.
            closure = 0f,
            lateClosure = 0f,
            stitchCompliance = 0f,
            maxSpeed = 4f,
            collisionRange = Clearance + 0.02f
        };

        /// <summary>Two points either side of the capsule's front, the clearance out, sewn to each other.</summary>
        private Vector3[] Drape(bool gpu, int frames)
        {
            float r = CapsuleBodyFixture.Radius + Clearance, a = LeftDegrees * Mathf.Deg2Rad, b = RightDegrees * Mathf.Deg2Rad;
            var start = new[] { new Vector3(-r * Mathf.Sin(a), Y, r * Mathf.Cos(a)), new Vector3(r * Mathf.Sin(b), Y, r * Mathf.Cos(b)) };
            var model = new ClothModel
            {
                ParticleCount = 2,
                InverseMass = new[] { 50f, 50f },
                Friction = new[] { 0.5f, 0.5f },
                // Each point is on the seam: no grip while it is open, as in a pattern.
                SeamPair = new[] { new Vector2Int(0, 1), new Vector2Int(1, 0) },
                Constraints = new[] { new ClothConstraint { a = 0, b = 1, rest = (start[1] - start[0]).magnitude, kind = (int)ConstraintKind.Stitch } },
                Colors = new[] { new int2(0, 1) }
            };
            IClothSolver solver = gpu ? new ClothSolverGpu() : (IClothSolver)new ClothSolverCpu();
            disposables.Add(solver);
            solver.Initialize(model, capsule.Body.Collider, start);
            solver.Step(Params(), frames);
            var x = new Vector3[2];
            solver.GetPositions(x);
            return x;
        }

        /// <summary>How far outside the capsule's side a point is (m; negative inside), at the seam's height far from its ends.</summary>
        private static float Outside(Vector3 p) => new Vector2(p.x, p.z).magnitude - CapsuleBodyFixture.Radius;

        private void AssertTheSeamClosedRoundTheFront(Vector3[] x, string solver)
        {
            string where = solver + ": " + x[0].ToString("F4") + " / " + x[1].ToString("F4");
            Assert.That(Outside(x[0]), Is.GreaterThan(-0.001f), "first point in the body, " + where);
            Assert.That(Outside(x[1]), Is.GreaterThan(-0.001f), "second point in the body, " + where);
            Assert.That((x[0] - x[1]).magnitude, Is.LessThan(0.002f), "the seam did not close, " + where);
            // It closes where the two halves meet going round the body: at its front.
            Assert.That(x[0].z, Is.GreaterThan(CapsuleBodyFixture.Radius), where);
        }

        [Test]
        public void WithoutFollowingCrossings_TheClosingSeamDragsItsPointsIntoTheBody()
        {
            ClothSolverShared.FollowCrossings = false;
            Vector3[] x = Drape(false, 60);
            // The reproduction: both points end on the straight line, far deeper than collision reaches.
            Assert.That(Outside(x[0]), Is.LessThan(-(Clearance + 0.02f)), x[0].ToString("F4"));
            Assert.That(Outside(x[1]), Is.LessThan(-(Clearance + 0.02f)), x[1].ToString("F4"));
        }

        [Test]
        public void AClosingSeamGoesRoundTheBody_CpuSolver()
        {
            ClothSolverShared.FollowCrossings = true;
            AssertTheSeamClosedRoundTheFront(Drape(false, 60), "CPU");
        }

        /// <summary>Two points held 1 cm apart, both 4 cm inside the capsule's front: deeper than collision reaches.</summary>
        private Vector3[] Deep(bool gpu)
        {
            float r = CapsuleBodyFixture.Radius - 0.04f;
            var start = new[] { new Vector3(-0.005f, Y, r), new Vector3(0.005f, Y, r) };
            var model = new ClothModel
            {
                ParticleCount = 2,
                InverseMass = new[] { 50f, 50f },
                Friction = new[] { 0.5f, 0.5f },
                Constraints = new[] { new ClothConstraint { a = 0, b = 1, rest = 0.01f, kind = (int)ConstraintKind.Stretch, compliance = 0f } },
                Colors = new[] { new int2(0, 1) }
            };
            IClothSolver solver = gpu ? new ClothSolverGpu() : (IClothSolver)new ClothSolverCpu();
            disposables.Add(solver);
            solver.Initialize(model, capsule.Body.Collider, start);
            // One frame of one substep: the rescue, at the frame's start, and nothing after it to move the points on (held
            // across the capsule's front ridge, they creep outwards over later substeps on every solver).
            SimParams one = Params();
            one.frameTime /= one.substeps;
            one.substeps = 1;
            solver.Step(one, 1);
            var x = new Vector3[2];
            solver.GetPositions(x);
            return x;
        }

        /// <summary>How far outside the capsule's faceted surface a point is (m; negative inside).</summary>
        private float OutsideFacets(Vector3 p) => capsule.Body.Collider.ClosestNear(p, 0.1f, out _, out _, out float d) ? d : float.NaN;

        [Test]
        public void APointDeeperInTheBodyThanCollisionReaches_IsBroughtOutOnceAFrame()
        {
            // The T-Shirt sample's armpit corner: one of its sewn copies went in while a body triangle was still in reach,
            // and stayed 35 mm in the arm.
            ClothSolverShared.FollowCrossings = false;
            Vector3[] left = Deep(false);
            Assert.That(Outside(left[0]), Is.LessThan(-(Clearance + 0.02f)), "without crossings it stays in, " + left[0].ToString("F4"));
            ClothSolverShared.FollowCrossings = true;
            Vector3[] cpu = Deep(false);
            // The clearance out from the nearest body triangle.
            foreach (Vector3 p in cpu) Assert.That(OutsideFacets(p), Is.EqualTo(Clearance).Within(0.0001f), "CPU " + p.ToString("F4"));
            if (!ClothSolverGpu.Supported) return;
            foreach (int singleGroupMax in new[] { singleGroupWas, 0 })
            {
                ClothSolverGpu.SingleGroupMaxParticles = singleGroupMax;
                Vector3[] gpu = Deep(true);
                for (int i = 0; i < 2; i++) Assert.That((gpu[i] - cpu[i]).magnitude, Is.LessThan(0.0001f), (singleGroupMax > 0 ? "GPU, one workgroup " : "GPU, a dispatch per stage ") + gpu[i].ToString("F4") + " vs CPU " + cpu[i].ToString("F4"));
            }
        }

        [Test]
        public void AClosingSeamGoesRoundTheBody_GpuSolverInBothWaysAgreesWithTheCpuSolver()
        {
            if (!ClothSolverGpu.Supported) Assert.Ignore("This machine cannot run compute shaders; the CPU solver is the one in use.");
            ClothSolverShared.FollowCrossings = true;
            Vector3[] cpu = Drape(false, 60);
            // Both GPU ways: the whole frame in one workgroup (CSFrame), and a dispatch per stage (CSCollide).
            foreach (int singleGroupMax in new[] { singleGroupWas, 0 })
            {
                ClothSolverGpu.SingleGroupMaxParticles = singleGroupMax;
                Vector3[] gpu = Drape(true, 60);
                string way = singleGroupMax > 0 ? "GPU, one workgroup" : "GPU, a dispatch per stage";
                AssertTheSeamClosedRoundTheFront(gpu, way);
                Assert.That((gpu[0] - cpu[0]).magnitude, Is.LessThan(0.0005f), way + " " + gpu[0].ToString("F4") + " vs CPU " + cpu[0].ToString("F4"));
                Assert.That((gpu[1] - cpu[1]).magnitude, Is.LessThan(0.0005f), way + " " + gpu[1].ToString("F4") + " vs CPU " + cpu[1].ToString("F4"));
            }
        }
    }
}
#endif
