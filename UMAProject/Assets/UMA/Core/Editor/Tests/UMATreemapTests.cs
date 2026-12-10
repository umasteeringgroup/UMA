using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NUnit.Framework;
using UnityEngine;

namespace UMA.Editors.Tests
{
    public sealed class UMATreemapTests
    {
        string tempRoot;

        [SetUp]
        public void SetUp()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "UMATreemapTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, true);
            }
        }

        static void WriteBytes(string path, int count)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, new byte[count]);
        }

        [Test]
        public void ScanSumsSizesSkipsIgnoredAndSortsLargestFirst()
        {
            WriteBytes(Path.Combine(tempRoot, "a.png"), 100);
            WriteBytes(Path.Combine(tempRoot, "a.png.meta"), 7);
            WriteBytes(Path.Combine(tempRoot, "Sub", "big.fbx"), 500);
            WriteBytes(Path.Combine(tempRoot, "Sub", "slot.asset"), 50);
            WriteBytes(Path.Combine(tempRoot, "Hidden~", "skip.png"), 1000);
            WriteBytes(Path.Combine(tempRoot, ".git", "skip.bin"), 1000);
            WriteBytes(Path.Combine(tempRoot, "temp.tmp"), 1000);

            UMATreemapNode root = UMATreemapScanner.Scan(tempRoot, "Assets", false, new UMATreemapScanProgress(), CancellationToken.None);

            Assert.AreEqual(650, root.Size);
            Assert.AreEqual(3, root.FileCount);
            Assert.AreEqual(2, root.Children.Count);
            Assert.AreEqual("Sub", root.Children[0].Name, "largest child first");
            Assert.AreEqual("Assets/Sub/big.fbx", root.Children[0].Children[0].AssetPath);
            Assert.AreEqual(500, root.CategorySizes[(int)UMATreemapCategory.Models]);
            Assert.AreEqual(50, root.CategorySizes[(int)UMATreemapCategory.DataAssets]);
            Assert.AreEqual(UMATreemapCategory.Models, root.DominantCategory);
            Assert.AreSame(root.Children[0], root.Find("Assets/Sub"));
            Assert.AreSame(root.Children[0], root.FindNearestFolder("Assets/Sub/Gone/Deeper"));
            Assert.AreSame(root, root.FindNearestFolder("Packages/Other"));

            UMATreemapNode withMeta = UMATreemapScanner.Scan(tempRoot, "Assets", true, null, CancellationToken.None);
            Assert.AreEqual(657, withMeta.Size);
            Assert.AreEqual(7, withMeta.CategorySizes[(int)UMATreemapCategory.Meta]);
        }

        [Test]
        public void DiskFolderScanCountsEveryFileAndUsesTheFullPath()
        {
            WriteBytes(Path.Combine(tempRoot, "a.png"), 100);
            WriteBytes(Path.Combine(tempRoot, "Hidden~", "kept.png"), 1000);
            WriteBytes(Path.Combine(tempRoot, ".git", "kept.bin"), 300);
            WriteBytes(Path.Combine(tempRoot, "temp.tmp"), 20);

            string treePath = tempRoot.Replace('\\', '/');
            var progress = new UMATreemapScanProgress();
            UMATreemapNode root = UMATreemapScanner.Scan(tempRoot, treePath, false, progress, CancellationToken.None, true);

            Assert.AreEqual(1420, root.Size, "Unity's ignore rules do not apply outside the project");
            Assert.AreEqual(4, root.FileCount);
            Assert.AreEqual(Path.GetFileName(tempRoot), root.Name);
            Assert.AreEqual(treePath + "/Hidden~/kept.png", root.Children[0].Children[0].AssetPath);
            Assert.AreSame(root.Children[0], root.Find(treePath + "/Hidden~"));
            Assert.AreSame(root, root.FindNearestFolder(treePath + "/Gone"));
            Assert.AreEqual(0, progress.Skipped);
        }

        [Test]
        public void ScanOfAnUnreadableRootThrowsWithThePath()
        {
            string missing = Path.Combine(tempRoot, "DoesNotExist");
            IOException error = Assert.Throws<IOException>(() =>
                UMATreemapScanner.Scan(missing, missing.Replace('\\', '/'), false, null, CancellationToken.None, true));
            StringAssert.Contains("DoesNotExist", error.Message);
        }

        [Test]
        public void RootPathEndingInSeparatorFindsChildren()
        {
            var root = new UMATreemapNode("/", "/", true, null);
            var usr = new UMATreemapNode("usr", "/usr", true, root);
            root.Children.Add(usr);
            Assert.AreSame(root, root.Find("/"));
            Assert.AreSame(usr, root.Find("/usr/"));
        }

        [Test]
        public void SquarifyFillsRectWithProportionalNonOverlappingBlocks()
        {
            var parent = new UMATreemapNode("Assets", "Assets", true, null);
            long[] sizes = { 6000, 6000, 4000, 3000, 2000, 2000, 1000, 500, 1, 0 };
            foreach (long size in sizes)
            {
                parent.Children.Add(new UMATreemapNode("f" + size, "Assets/f" + size, false, parent) { Size = size });
            }
            long total = 0;
            foreach (long size in sizes)
            {
                total += size;
            }

            Rect rect = new Rect(10f, 20f, 600f, 400f);
            var placed = new List<KeyValuePair<UMATreemapNode, Rect>>();
            UMATreemapLayout.Squarify(parent.Children, rect, placed);

            Assert.AreEqual(sizes.Length - 1, placed.Count, "zero-size item gets no block");
            double areaSum = 0;
            for (int i = 0; i < placed.Count; i++)
            {
                Rect r = placed[i].Value;
                areaSum += r.width * r.height;
                Assert.GreaterOrEqual(r.xMin, rect.xMin - 0.01f);
                Assert.GreaterOrEqual(r.yMin, rect.yMin - 0.01f);
                Assert.LessOrEqual(r.xMax, rect.xMax + 0.01f);
                Assert.LessOrEqual(r.yMax, rect.yMax + 0.01f);
                double expected = (double)placed[i].Key.Size / total * rect.width * rect.height;
                Assert.AreEqual(expected, r.width * r.height, Math.Max(1.0, expected * 0.01), placed[i].Key.Name);
                for (int j = i + 1; j < placed.Count; j++)
                {
                    Rect o = placed[j].Value;
                    float overlapW = Mathf.Min(r.xMax, o.xMax) - Mathf.Max(r.xMin, o.xMin);
                    float overlapH = Mathf.Min(r.yMax, o.yMax) - Mathf.Max(r.yMin, o.yMin);
                    Assert.IsFalse(overlapW > 0.01f && overlapH > 0.01f, placed[i].Key.Name + " overlaps " + placed[j].Key.Name);
                }
            }
            Assert.AreEqual(rect.width * rect.height, areaSum, rect.width * rect.height * 0.001);
        }
    }
}
