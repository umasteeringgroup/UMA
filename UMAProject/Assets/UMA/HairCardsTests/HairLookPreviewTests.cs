#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace UMA.HairCards.Editor.Tests
{
    /// <summary>Look Preview renderer: presets, readback, change detection and clean-up.</summary>
    public sealed class HairLookPreviewTests
    {
        private const string ExampleGroomPath = "Assets/UMAProjectData/HairCards/Examples/PointySwept/Pointy_HairGroom.asset";
        private readonly List<UnityEngine.Object> temporary = new List<UnityEngine.Object>();
        private HairLookPreview preview;

        [TearDown]
        public void TearDown()
        {
            preview?.Dispose();
            preview = null;
            foreach (UnityEngine.Object item in temporary)
                if (item != null) UnityEngine.Object.DestroyImmediate(item);
            temporary.Clear();
        }

        private static HairGroomAsset LoadExample()
        {
            var groom = AssetDatabase.LoadAssetAtPath<HairGroomAsset>(ExampleGroomPath);
            if (groom == null || groom.SourceMesh == null) Assert.Ignore("The Hair Cards examples are not installed.");
            return groom;
        }

        private Color32[] Capture(HairGroomAsset groom, HairLookLighting lighting, int width, int height, float yaw = 35f)
        {
            preview ??= new HairLookPreview();
            RenderTexture target = preview.Render(groom, lighting, yaw, 6f, 1f, width, height);
            Assert.AreEqual(width, target.width);
            Assert.AreEqual(height, target.height);
            Texture2D texture = preview.ReadBack();
            try
            {
                Assert.AreEqual(width, texture.width);
                Assert.AreEqual(height, texture.height);
                return texture.GetPixels32();
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }

        private static double Deviation(Color32[] pixels)
        {
            double sum = 0d, squares = 0d;
            foreach (Color32 c in pixels)
            {
                double l = (c.r + c.g + c.b) / 3d;
                sum += l;
                squares += l * l;
            }
            double mean = sum / pixels.Length;
            return Math.Sqrt(Math.Max(0d, squares / pixels.Length - mean * mean));
        }

        private static double MeanDifference(Color32[] a, Color32[] b)
        {
            double sum = 0d;
            for (int i = 0; i < a.Length; i++)
                sum += Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b);
            return sum / (a.Length * 3d);
        }

        private static int CountPreviewObjects()
        {
            int count = 0;
            foreach (UnityEngine.Object item in Resources.FindObjectsOfTypeAll<UnityEngine.Object>())
                if (item != null && (item.name.StartsWith(HairLookPreview.ObjectPrefix, StringComparison.Ordinal) ||
                                     item.name.EndsWith(" Runtime Hair", StringComparison.Ordinal) ||
                                     item.name.EndsWith("(Generated Hair)", StringComparison.Ordinal)))
                    count++;
            return count;
        }

        [Test]
        public void EveryPresetRendersAVariedImageOfTheRequestedSize()
        {
            HairGroomAsset groom = LoadExample();
            foreach (HairLookLighting lighting in Enum.GetValues(typeof(HairLookLighting)))
            {
                Color32[] pixels = Capture(groom, lighting, 160, 120);
                Assert.AreEqual(160 * 120, pixels.Length);
                Assert.Greater(Deviation(pixels), 4d, lighting + " rendered a flat image.");
            }
            Assert.Greater(preview.CardCount, 0);
            Assert.Greater(preview.VertexCount, 0);
            Assert.Greater(preview.TriangleCount, 0);
            Assert.AreEqual(1, preview.BuildCount, "Changing the preset must not regenerate the hair.");
        }

        [Test]
        public void PresetsLookDifferentFromEachOther()
        {
            HairGroomAsset groom = LoadExample();
            var images = new Dictionary<HairLookLighting, Color32[]>();
            foreach (HairLookLighting lighting in Enum.GetValues(typeof(HairLookLighting)))
                images[lighting] = Capture(groom, lighting, 128, 128);
            var keys = new List<HairLookLighting>(images.Keys);
            for (int i = 0; i < keys.Count; i++)
                for (int j = i + 1; j < keys.Count; j++)
                    Assert.Greater(MeanDifference(images[keys[i]], images[keys[j]]), 6d,
                        $"{keys[i]} and {keys[j]} look the same.");
        }

        [Test]
        public void DisposeRemovesEverythingThePreviewCreated()
        {
            HairGroomAsset groom = LoadExample();
            int scenes = EditorSceneManager.previewSceneCount;
            int objects = CountPreviewObjects();
            Capture(groom, HairLookLighting.Studio, 96, 96);
            Capture(groom, HairLookLighting.NightPointLight, 64, 80);
            Assert.AreEqual(scenes + 1, EditorSceneManager.previewSceneCount);
            Assert.Greater(CountPreviewObjects(), objects);
            preview.Dispose();
            Assert.AreEqual(scenes, EditorSceneManager.previewSceneCount, "The preview scene was left open.");
            Assert.AreEqual(objects, CountPreviewObjects(), "Preview objects were left behind.");
            Assert.Throws<ObjectDisposedException>(() => preview.Render(groom, HairLookLighting.Studio, 0f, 0f, 1f, 32, 32));
            preview.Dispose();
        }

        [Test]
        public void PreviewingDoesNotDirtyTheGroom()
        {
            HairGroomAsset groom = LoadExample();
            bool dirty = EditorUtility.IsDirty(groom);
            int dirtyCount = EditorUtility.GetDirtyCount(groom);
            foreach (HairLookLighting lighting in Enum.GetValues(typeof(HairLookLighting)))
                Capture(groom, lighting, 64, 64);
            Assert.AreEqual(dirty, EditorUtility.IsDirty(groom));
            Assert.AreEqual(dirtyCount, EditorUtility.GetDirtyCount(groom));
        }

        [Test]
        public void RebuildsOnlyWhenTheGroomChanges()
        {
            HairGroomAsset copy = UnityEngine.Object.Instantiate(LoadExample());
            copy.hideFlags = HideFlags.HideAndDontSave;
            temporary.Add(copy);
            Capture(copy, HairLookLighting.Studio, 64, 64);
            Capture(copy, HairLookLighting.Studio, 64, 64, 120f);
            Assert.AreEqual(1, preview.BuildCount);
            Assert.IsFalse(preview.NeedsRefresh(copy));
            EditorUtility.SetDirty(copy);
            Assert.IsTrue(preview.NeedsRefresh(copy));
            Capture(copy, HairLookLighting.Studio, 64, 64);
            Assert.AreEqual(2, preview.BuildCount);
            Assert.IsFalse(preview.NeedsRefresh(copy));
        }

        [Test]
        public void FacingIsDetectedFromTheHeadShape()
        {
            HairGroomAsset groom = LoadExample();
            Mesh source = groom.SourceMesh;
            if (!source.isReadable) Assert.Ignore("The example source mesh is not readable.");
            Capture(groom, HairLookLighting.Studio, 32, 32);
            Bounds hair = preview.HairBounds;
            bool facesBackward = HairLookPreview.DetectFacesBackward(source, hair);
            Assert.AreEqual(facesBackward, preview.FacesBackward);

            Mesh mirrored = UnityEngine.Object.Instantiate(source);
            mirrored.hideFlags = HideFlags.HideAndDontSave;
            temporary.Add(mirrored);
            Vector3[] vertices = mirrored.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i].z = -vertices[i].z;
            mirrored.vertices = vertices;
            Bounds mirroredHair = new Bounds(new Vector3(hair.center.x, hair.center.y, -hair.center.z), hair.size);
            Assert.AreNotEqual(facesBackward, HairLookPreview.DetectFacesBackward(mirrored, mirroredHair),
                "Mirroring the head front to back must flip the detected facing.");
        }

        [Test]
        public void WindowTurntableAndViewsWithoutShowingIt()
        {
            var window = ScriptableObject.CreateInstance<HairLookPreviewWindow>();
            try
            {
                window.SetView(HairLookPreviewWindow.View.Side);
                Assert.AreEqual(90f, window.Yaw);
                window.Turntable = true;
                window.TurntableSpeed = 30f;
                window.AdvanceTurntable(1f);
                Assert.AreEqual(120f, window.Yaw, 0.001f);
                window.RotateLights = true;
                window.AdvanceTurntable(2f);
                Assert.AreEqual(120f, window.Yaw, 0.001f);
                Assert.AreEqual(60f, window.LightYaw, 0.001f);
                window.SetView(HairLookPreviewWindow.View.Back);
                Assert.AreEqual(180f, window.Yaw);
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
        }
    }
}
#endif
