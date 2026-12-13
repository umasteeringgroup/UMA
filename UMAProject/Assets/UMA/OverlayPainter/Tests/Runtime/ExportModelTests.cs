#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEngine;

namespace UMA.TexturePaint.Tests
{
    public sealed class ExportModelTests
    {
        [Test]
        public void LegacyAllChannelsTemplateAddsNewSkinMaterialChannels()
        {
            TexturePaintExportTemplate template = ScriptableObject.CreateInstance<TexturePaintExportTemplate>();
            template.version = 3;
            template.channels = TexturePaintChannelMask.Albedo | TexturePaintChannelMask.Normal |
                TexturePaintChannelMask.Metallic | TexturePaintChannelMask.Roughness |
                TexturePaintChannelMask.AmbientOcclusion | TexturePaintChannelMask.Emission |
                TexturePaintChannelMask.Custom;

            template.Migrate();

            Assert.That(template.version, Is.EqualTo(TexturePaintExportTemplate.CurrentVersion));
            Assert.That(template.Includes(TexturePaintChannel.SkinColorMask), Is.True);
            Assert.That(template.Includes(TexturePaintChannel.Thickness), Is.True);
            Assert.That(template.Includes(TexturePaintChannel.DetailMask), Is.True);
            Assert.That(template.Includes(TexturePaintChannel.NormalControl), Is.True);
            Object.DestroyImmediate(template);
        }

        [Test]
        public void FingerprintSeparatesTopologyUvAndGeometryChanges()
        {
            Mesh mesh = MakeQuad();
            TexturePaintSurfaceFingerprint baseline = TexturePaintSurfaceFingerprintUtility.Compute(mesh);
            Vector2[] uv = mesh.uv; uv[1] = new Vector2(0.75f, 0f); mesh.uv = uv;
            TexturePaintSurfaceFingerprint uvChanged = TexturePaintSurfaceFingerprintUtility.Compute(mesh);
            Assert.That(uvChanged.topology, Is.EqualTo(baseline.topology));
            Assert.That(uvChanged.geometry, Is.EqualTo(baseline.geometry));
            Assert.That(uvChanged.uv, Is.Not.EqualTo(baseline.uv));
            int[] triangles = mesh.triangles; mesh.triangles = new[] { triangles[0], triangles[2], triangles[1], triangles[3], triangles[2], triangles[0] };
            TexturePaintSurfaceFingerprint topologyChanged = TexturePaintSurfaceFingerprintUtility.Compute(mesh);
            Assert.That(topologyChanged.topology, Is.Not.EqualTo(uvChanged.topology));
            Vector3[] vertices = mesh.vertices; vertices[0] += Vector3.forward; mesh.vertices = vertices;
            TexturePaintSurfaceFingerprint geometryChanged = TexturePaintSurfaceFingerprintUtility.Compute(mesh);
            Assert.That(geometryChanged.geometry, Is.Not.EqualTo(topologyChanged.geometry));
            Object.DestroyImmediate(mesh);
        }

        private static Mesh MakeQuad()
        {
            return new Mesh
            {
                vertices = new[] { Vector3.zero, Vector3.right, Vector3.up, Vector3.one },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one },
                triangles = new[] { 0, 1, 2, 2, 1, 3 }
            };
        }
    }
}
#endif
