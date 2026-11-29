#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UMA.HairCards.Editor.Tests
{
    /// <summary>Volume normals and card layers: both change only what they say they change,
    /// and both are off for profiles and groups that never asked for them.</summary>
    public sealed class HairCardLayerTests
    {
        private HairCardProfileAsset profile;
        private HairAtlasProfileAsset atlas;

        [SetUp]
        public void SetUp()
        {
            profile = ScriptableObject.CreateInstance<HairCardProfileAsset>();
            profile.Configure(HairCardShape.Ribbon, .01f, .01f, 5, generateBackfaces: false);
            profile.ConfigureRibbon(1, 0f, false);
            atlas = ScriptableObject.CreateInstance<HairAtlasProfileAsset>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(profile);
            Object.DestroyImmediate(atlas);
        }

        // Cards standing on a unit-ish sphere of roots around the origin, growing sideways so the
        // flat card normal and the outward direction clearly differ.
        private HairEvaluationResult Cards(int count, List<HairCardLayer> layers = null, bool withAtlas = false)
        {
            var evaluation = new HairEvaluationResult();
            for (int i = 0; i < count; i++)
            {
                float angle = i * 2.399963f, height = count == 1 ? 0f : Mathf.Lerp(-.6f, .6f, i / (count - 1f));
                float ring = Mathf.Sqrt(1f - height * height);
                Vector3 normal = new Vector3(Mathf.Cos(angle) * ring, height, Mathf.Sin(angle) * ring);
                Vector3 along = Vector3.Cross(normal, Vector3.up).normalized;
                var curve = new HairEvaluatedCurve
                {
                    curveId = "card" + i, seed = 7919 * (i + 1), profile = profile, rootNormal = normal,
                    cardLayers = layers, atlas = withAtlas ? atlas : null
                };
                for (int point = 0; point < 5; point++)
                    curve.points.Add(new HairCurvePoint(normal * .1f + along * (.02f * point), .01f, 0));
                evaluation.curves.Add(curve);
            }
            return evaluation;
        }

        private static Vector3 RootCentre(HairEvaluationResult evaluation)
        {
            Vector3 sum = Vector3.zero;
            foreach (var curve in evaluation.curves) sum += curve.points[0].position;
            return sum / evaluation.curves.Count;
        }

        [Test]
        public void ZeroBlendLeavesCardNormalsExactlyAsBefore()
        {
            var evaluation = Cards(6);
            using var before = HairCardMeshGenerator.Build(evaluation);
            Vector3[] expected = before.mesh.normals;
            profile.ConfigureNormals(HairCardNormalSource.ScalpAtRoot, 0f);
            using var after = HairCardMeshGenerator.Build(evaluation);
            Assert.That(after.mesh.normals, Is.EqualTo(expected));
        }

        [Test]
        public void HeadVolumeBlendPointsNormalsAwayFromTheRootCentre()
        {
            var evaluation = Cards(8);
            using var flat = HairCardMeshGenerator.Build(evaluation);
            profile.ConfigureNormals(HairCardNormalSource.HeadVolume, 1f);
            using var bent = HairCardMeshGenerator.Build(evaluation);
            Vector3 centre = RootCentre(evaluation);
            Vector3[] vertices = bent.mesh.vertices, normals = bent.mesh.normals;
            for (int i = 0; i < vertices.Length; i++)
                Assert.That(Vector3.Distance(normals[i], (vertices[i] - centre).normalized), Is.LessThan(1e-4f), "vertex " + i);
            // Shading only: nothing else about the mesh may move.
            Assert.That(bent.mesh.vertices, Is.EqualTo(flat.mesh.vertices));
            Assert.That(bent.mesh.triangles, Is.EqualTo(flat.mesh.triangles));
            Assert.That(bent.mesh.uv, Is.EqualTo(flat.mesh.uv));
            Assert.That(bent.mesh.tangents, Is.EqualTo(flat.mesh.tangents));
            Assert.That(bent.mesh.normals, Is.Not.EqualTo(flat.mesh.normals));
        }

        [Test]
        public void ScalpAtRootBlendUsesEachCardsRootNormal()
        {
            var evaluation = Cards(5);
            profile.ConfigureNormals(HairCardNormalSource.ScalpAtRoot, 1f);
            using var bent = HairCardMeshGenerator.Build(evaluation, "cards", true);
            Vector3[] normals = bent.mesh.normals;
            foreach (HairCardSpan span in bent.cards)
                for (int i = span.vertexStart; i < span.vertexStart + span.vertexCount; i++)
                    Assert.That(Vector3.Distance(normals[i], span.curve.rootNormal.normalized), Is.LessThan(1e-4f));
        }

        [Test]
        public void PartialBlendStaysUnitLengthAndBetweenTheTwoNormals()
        {
            var evaluation = Cards(8);
            using var flat = HairCardMeshGenerator.Build(evaluation);
            profile.ConfigureNormals(HairCardNormalSource.HeadVolume, .5f);
            using var half = HairCardMeshGenerator.Build(evaluation);
            Vector3 centre = RootCentre(evaluation);
            Vector3[] vertices = half.mesh.vertices, normals = half.mesh.normals, original = flat.mesh.normals;
            for (int i = 0; i < normals.Length; i++)
            {
                Assert.That(normals[i].magnitude, Is.EqualTo(1f).Within(1e-4f));
                Vector3 outward = (vertices[i] - centre).normalized;
                if (Vector3.Dot(original[i], outward) < -.99f) continue; // opposed: the card normal is kept
                Assert.That(Vector3.Dot(normals[i], outward), Is.GreaterThanOrEqualTo(Vector3.Dot(original[i], outward) - 1e-4f));
            }
        }

        [Test]
        public void LayerPickIsStableHonoursSharesAndSkipsEmptyLayers()
        {
            Assert.That(HairCardLayer.Pick(null, 1u), Is.Null);
            Assert.That(HairCardLayer.Pick(new List<HairCardLayer>(), 1u), Is.Null);
            var unused = new HairCardLayer { name = "unused", share = 0f };
            Assert.That(HairCardLayer.Pick(new List<HairCardLayer> { unused }, 1u), Is.Null);
            var a = new HairCardLayer { name = "a", share = 3f };
            var b = new HairCardLayer { name = "b", share = 1f };
            var layers = new List<HairCardLayer> { a, unused, b };
            int countA = 0;
            for (uint hash = 0; hash < 4000u; hash++)
            {
                HairCardLayer picked = HairCardLayer.Pick(layers, hash * 40503u + 17u);
                Assert.That(picked, Is.Not.SameAs(unused));
                Assert.That(HairCardLayer.Pick(layers, hash * 40503u + 17u), Is.SameAs(picked));
                if (picked == a) countA++;
            }
            Assert.That(countA / 4000f, Is.EqualTo(.75f).Within(.05f));
        }

        [Test]
        public void LayerWidthAndLiftChangeOnlyThatAndKeepRootsOnTheScalp()
        {
            using var plain = HairCardMeshGenerator.Build(Cards(4));
            var layer = new HairCardLayer { share = 1f, widthScale = 2f, lift = .01f };
            var evaluation = Cards(4, new List<HairCardLayer> { layer });
            using var layered = HairCardMeshGenerator.Build(evaluation, "cards", true);
            Assert.That(layered.mesh.triangles, Is.EqualTo(plain.mesh.triangles));
            Assert.That(layered.mesh.uv, Is.EqualTo(plain.mesh.uv));
            Vector3 centre = RootCentre(evaluation);
            Vector3[] before = plain.mesh.vertices, after = layered.mesh.vertices;
            foreach (HairCardSpan span in layered.cards)
            {
                int first = span.vertexStart, last = span.vertexStart + span.vertexCount - 2;
                // Two columns per row: the root row doubles in width and does not lift.
                Assert.That(Vector3.Distance(after[first], after[first + 1]), Is.EqualTo(2f * Vector3.Distance(before[first], before[first + 1])).Within(1e-5f));
                Assert.That((after[first] + after[first + 1]) * .5f, Is.EqualTo((before[first] + before[first + 1]) * .5f).Using(Vector3EqualityComparer(1e-5f)));
                // The tip row moves outward by about the full lift.
                Vector3 tipBefore = (before[last] + before[last + 1]) * .5f, tipAfter = (after[last] + after[last + 1]) * .5f;
                Assert.That((tipAfter - centre).magnitude - (tipBefore - centre).magnitude, Is.EqualTo(.01f).Within(5e-4f));
            }
        }

        [Test]
        public void StripTagRestrictsUvSetsAndUnknownTagFallsBack()
        {
            Rect dense = new Rect(0f, 0f, .25f, 1f), wispy = new Rect(.5f, 0f, .25f, 1f);
            atlas.CreateRegion("dense", dense).tags = new[] { HairCardLayer.DenseTag };
            atlas.CreateRegion("wispy", wispy).tags = new[] { HairCardLayer.WispyTag };
            var layer = new HairCardLayer { share = 1f, stripTag = HairCardLayer.DenseTag };
            using (var tagged = HairCardMeshGenerator.Build(Cards(40, new List<HairCardLayer> { layer }, true)))
                Assert.That(tagged.mesh.uv.All(uv => uv.x <= dense.xMax + 1e-5f), "every card must use the dense strip");
            layer.stripTag = "no-such-tag";
            using (var fallback = HairCardMeshGenerator.Build(Cards(40, new List<HairCardLayer> { layer }, true)))
            {
                Vector2[] uvs = fallback.mesh.uv;
                Assert.That(uvs.Any(uv => uv.x <= dense.xMax + 1e-5f) && uvs.Any(uv => uv.x >= wispy.xMin - 1e-5f),
                    "an unmatched tag must use the group's normal UV sets");
            }
        }

        [Test]
        public void RoleDefaultsGiveLayersOnlyWhereTheyMakeSense()
        {
            Assert.That(HairCardLayer.DefaultsFor(HairGroupRole.Coverage).Select(l => l.stripTag),
                Is.EqualTo(new[] { HairCardLayer.DenseTag, HairCardLayer.MediumTag, HairCardLayer.WispyTag }));
            Assert.That(HairCardLayer.DefaultsFor(HairGroupRole.Flyaway).Count, Is.EqualTo(1));
            Assert.That(HairCardLayer.DefaultsFor(HairGroupRole.Lashes), Is.Empty);
            foreach (HairGroupRole role in System.Enum.GetValues(typeof(HairGroupRole)))
            {
                List<HairCardLayer> layers = HairCardLayer.DefaultsFor(role);
                // The base shell stays on the scalp; lifts only grow outward.
                for (int i = 1; i < layers.Count; i++) Assert.That(layers[i].lift, Is.GreaterThanOrEqualTo(layers[i - 1].lift));
            }
        }

        private static IEqualityComparer<Vector3> Vector3EqualityComparer(float tolerance) => new Within(tolerance);
        private sealed class Within : IEqualityComparer<Vector3>
        {
            private readonly float tolerance;
            public Within(float tolerance) => this.tolerance = tolerance;
            public bool Equals(Vector3 a, Vector3 b) => Vector3.Distance(a, b) <= tolerance;
            public int GetHashCode(Vector3 value) => 0;
        }
    [Test]
        public void LayeredPresetStyleAddsCardWavesAndKeepsLengthModifier()
        {
            var created = new List<UnityEngine.Object>();
            try
            {
                foreach (HairStrandStyle style in System.Enum.GetValues(typeof(HairStrandStyle)))
                {
                    var groom = ScriptableObject.CreateInstance<HairGroomAsset>(); created.Add(groom);
                    var group = new HairGroup(); groom.Groups.Add(group);
                    group.atlas = ScriptableObject.CreateInstance<HairAtlasProfileAsset>(); created.Add(group.atlas);
                    group.atlas.material = new Material(Shader.Find("Universal Render Pipeline/Lit")); created.Add(group.atlas.material);
                    group.generation.cards.modifiers.Add(new HairModifierSettings { name = "Envelope", type = HairModifierType.Length, amount = 1.2f });
                    group.generation.cards.modifiers.Add(new HairModifierSettings { name = "Old ringlets", type = HairModifierType.Ringlets });

                    UMA.HairCards.Editor.HairGenerationEditor.ApplyLayeredPreset(groom, group, null, style);
                    if (group.profile != null) created.Add(group.profile);

                    List<HairModifierSettings> cards = group.generation.cards.modifiers;
                    Assert.IsTrue(cards.Exists(m => m.type == HairModifierType.Length && Mathf.Approximately(m.amount, 1.2f)), style + ": length envelope kept");
                    Assert.IsFalse(cards.Exists(m => m.type == HairModifierType.Ringlets), style + ": ringlets replaced");
                    List<HairModifierSettings> clumps = group.generation.clumps[0].modifiers;
                    bool waves = clumps.Exists(m => m.type == HairModifierType.Wave), curls = clumps.Exists(m => m.type == HairModifierType.Curl);
                    Assert.AreEqual(style == HairStrandStyle.Wavy, waves, style + ": clump waves");
                    Assert.AreEqual(style == HairStrandStyle.Curly, curls, style + ": clump curls");
                    Assert.AreEqual(style != HairStrandStyle.Straight, cards.Exists(m => m.type == HairModifierType.Wave), style + ": card wave variation");
                    Assert.Greater(group.cardLayers.Count, 0, style + ": layers");
                }
            }
            finally { foreach (UnityEngine.Object o in created) if (o != null) UnityEngine.Object.DestroyImmediate(o); }
        }
    [Test]
        public void HairstyleDrapeHangsGuidesAtTheChosenLengthOutsideTheSkull()
        {
            // Roots on the upper half of a 9 cm sphere, like a scalp.
            var centre = new Vector3(0f, 1.7f, 0f); const float radius = 0.09f, length = 0.3f;
            var guides = new List<HairGuide>();
            for (int i = 0; i < 60; i++)
            {
                float yaw = i * 2.399963f, height = 0.15f + 0.85f * ((i * 7) % 60) / 59f;
                float ring = Mathf.Sqrt(1f - height * height);
                var normal = new Vector3(Mathf.Cos(yaw) * ring, height, Mathf.Sin(yaw) * ring);
                var guide = new HairGuide();
                guide.root.SetCachedPose(centre + normal * radius, normal);
                guide.points.Add(new HairGuidePoint { position = centre + normal * radius, width = 0.01f });
                guides.Add(guide);
            }

            UMA.HairCards.Editor.HairQuickStyle.Drape(guides, length);

            foreach (HairGuide guide in guides)
            {
                float total = 0f;
                for (int p = 1; p < guide.points.Count; p++) total += Vector3.Distance(guide.points[p - 1].position, guide.points[p].position);
                Assert.Greater(guide.points.Count, 4);
                Assert.That(total, Is.InRange(length * 0.8f, length * 1.6f), "strand length");
                Vector3 tip = guide.points[guide.points.Count - 1].position;
                Assert.Less(tip.y, guide.points[0].position.y, "tips hang below their roots");
                for (int p = 1; p < guide.points.Count; p++)
                {
                    Vector3 offset = guide.points[p].position - centre;
                    if (offset.y > -radius * 0.5f) Assert.Greater(offset.magnitude, radius * 0.9f, "points stay outside the skull");
                }
            }
        }
    }
}
#endif
