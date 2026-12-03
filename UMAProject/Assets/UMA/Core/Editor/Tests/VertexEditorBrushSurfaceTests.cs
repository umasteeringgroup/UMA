#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// The Vertex Editor's brush: which surface the ray finds, which way the brush faces on two-layer
    /// cloth, and the normals the Normals tools work out.
    /// </summary>
    public sealed class VertexEditorBrushSurfaceTests
    {
        private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

        private static object Call(string method, params object[] arguments)
        {
            MethodInfo info = typeof(VertexEditorStage).GetMethod(method, PrivateStatic);
            Assert.That(info, Is.Not.Null, "VertexEditorStage." + method);
            return info.Invoke(null, arguments);
        }

        [Test]
        public void SlotVertexRangesAreTakenFromTheCombinerWhenTheyTileTheMesh()
        {
            // The combiner groups slots by material, so a slot later in the recipe can come first in the mesh
            // (shorts before the bra). Ranges out of recipe order that tile the mesh are used as they are.
            var outOfOrder = new List<Vector2Int> { new Vector2Int(0, 100), new Vector2Int(160, 200), new Vector2Int(100, 160) };
            Assert.That(VertexEditorStage.SlotRangesTileMesh(outOfOrder, 200), Is.True);
            Assert.That(VertexEditorStage.SlotRangesTileMesh(outOfOrder, 250), Is.False, "A gap: not every vertex has a slot.");
            Assert.That(VertexEditorStage.SlotRangesTileMesh(outOfOrder, 180), Is.False, "A range past the end of the mesh.");
            var overlapping = new List<Vector2Int> { new Vector2Int(0, 100), new Vector2Int(90, 200) };
            Assert.That(VertexEditorStage.SlotRangesTileMesh(overlapping, 200), Is.False, "Stale offsets that overlap.");
            Assert.That(VertexEditorStage.SlotRangesTileMesh(new List<Vector2Int> { new Vector2Int(-1, 199) }, 200), Is.False);
            Assert.That(VertexEditorStage.SlotRangesTileMesh(new List<Vector2Int>(), 0), Is.False);
        }

        [Test]
        public void BrushFacesOutOnTwoLayerCloth()
        {
            // An outer layer facing +Z and, 3 mm behind it, a denser inner layer facing -Z, as on the
            // UMA 2 chainmail helmet. Every normal within the radius averages to pointing inward.
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            for (int x = -2; x <= 2; x++)
            {
                vertices.Add(new Vector3(x * 0.005f, 0f, 0f));
                normals.Add(Vector3.forward);
            }
            for (int x = -4; x <= 4; x++)
            {
                vertices.Add(new Vector3(x * 0.0025f, 0f, -0.003f));
                normals.Add(Vector3.back);
            }
            Vector3 all = Vector3.zero;
            foreach (Vector3 normal in normals) all += normal;
            Assert.That(all.z, Is.LessThan(0f), "Averaging both layers points the brush inward.");

            Func<float, float> falloff = x => 1f - x;
            var brush = (Vector3)Call("AverageFacingNormal",
                vertices, normals, 0, vertices.Count, Vector3.zero, 0.028f, Vector3.forward, falloff);
            Assert.That(Vector3.Dot(brush, Vector3.forward), Is.GreaterThan(0.999f));

            // Nothing on the hit side within the radius: the brush faces the hit face.
            var none = (Vector3)Call("AverageFacingNormal",
                vertices, normals, 0, vertices.Count, new Vector3(1f, 0f, 0f), 0.028f, Vector3.up, falloff);
            Assert.That(none, Is.EqualTo(Vector3.up));
        }

        [Test]
        public void VertexNormalAdjustmentKeepsTangentHandedness()
        {
            var adjustment = new VertexNormalAdjustment
            {
                vertexIndex = 0,
                weight = 1f,
                normal = Vector3.up,
                tangent = Vector3.right,
                rotation = Quaternion.identity
            };
            var mesh = new MeshDetails
            {
                normals = new[] { Vector3.forward },
                tangents = new[] { new Vector4(0f, 1f, 0f, -1f) }
            };
            adjustment.Apply(mesh, mesh);
            Assert.That(mesh.normals[0], Is.EqualTo(Vector3.up));
            Assert.That(mesh.tangents[0], Is.EqualTo(new Vector4(1f, 0f, 0f, -1f)));

            adjustment.weight = 0.5f;
            mesh.tangents[0] = new Vector4(0f, 1f, 0f, -1f);
            adjustment.Apply(mesh, mesh);
            Assert.That(mesh.tangents[0].w, Is.EqualTo(-1f));
        }
    }
}
#endif
