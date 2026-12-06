#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// Recompress PNG in Texture Tools. Oxipng itself is not installed on test machines, so a small
    /// script stands in for it: it answers "--version" and copies a prepared PNG to the "--out" path.
    /// </summary>
    public sealed class UMAOxipngTests
    {
        private const string StubSourceVariable = "UMA_OXIPNG_STUB_SOURCE";
        private string folder, stubFolder, savedPath;

        [SetUp]
        public void SetUp()
        {
            folder = "Assets/UMAOxipngTests-" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
            stubFolder = Path.Combine(Path.GetTempPath(), "UMAOxipngTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stubFolder);
            savedPath = EditorPrefs.HasKey(UMAOxipng.PathPreference) ? EditorPrefs.GetString(UMAOxipng.PathPreference) : null;
        }

        [TearDown]
        public void TearDown()
        {
            // Put the maintainer's own Oxipng choice back.
            UMAOxipng.ConfiguredPath = savedPath;
            UMAOxipng.GetStatus(refresh: true);
            Environment.SetEnvironmentVariable(StubSourceVariable, null);
            AssetDatabase.DeleteAsset(folder);
            try { Directory.Delete(stubFolder, true); } catch (IOException) { }
        }

        private static Color32[] Pixels(int width, int height, int seed)
        {
            var pixels = new Color32[width * height];
            var random = new System.Random(seed);
            for (int i = 0; i < pixels.Length; i++)
            {
                byte v = (byte)random.Next(256);
                pixels[i] = new Color32(v, (byte)(255 - v), (byte)(v / 2), 255);
            }
            return pixels;
        }

        private static byte[] Encode(Color32[] pixels, int width, int height, TextureFormat format)
        {
            var texture = new Texture2D(width, height, format, false, true);
            try
            {
                texture.SetPixels32(pixels);
                texture.Apply();
                return texture.EncodeToPNG();
            }
            finally { Object.DestroyImmediate(texture); }
        }

        private string CreatePng(string name, byte[] bytes)
        {
            string path = folder + "/" + name + ".png";
            File.WriteAllBytes(path, bytes);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = false;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = 256;
            importer.SaveAndReimport();
            return AssetDatabase.AssetPathToGUID(path);
        }

        /// <summary>Writes a fake Oxipng and selects it in the preferences.</summary>
        private string UseStub(string versionLine = "oxipng 9.9.9-stub")
        {
            bool windows = Application.platform == RuntimePlatform.WindowsEditor;
            string stub = Path.Combine(stubFolder, windows ? "oxipng-stub.cmd" : "oxipng-stub.sh");
            if (windows)
            {
                File.WriteAllText(stub,
                    "@echo off\r\n" +
                    "if \"%~1\"==\"--version\" (echo " + versionLine + "& exit /b 0)\r\n" +
                    "set \"OUT=\"\r\n" +
                    ":loop\r\n" +
                    "if \"%~1\"==\"\" goto done\r\n" +
                    "if \"%~1\"==\"--out\" set \"OUT=%~2\"\r\n" +
                    "shift\r\n" +
                    "goto loop\r\n" +
                    ":done\r\n" +
                    "copy /y \"%" + StubSourceVariable + "%\" \"%OUT%\" >nul\r\n");
            }
            else
            {
                File.WriteAllText(stub,
                    "#!/bin/sh\n" +
                    "if [ \"$1\" = \"--version\" ]; then echo \"" + versionLine + "\"; exit 0; fi\n" +
                    "OUT=\"\"\n" +
                    "while [ $# -gt 0 ]; do if [ \"$1\" = \"--out\" ]; then OUT=\"$2\"; fi; shift; done\n" +
                    "cp \"$" + StubSourceVariable + "\" \"$OUT\"\n");
                Process.Start("/bin/chmod", "+x \"" + stub + "\"")?.WaitForExit();
            }
            UMAOxipng.ConfiguredPath = stub;
            return stub;
        }

        private string StubOutput(byte[] bytes)
        {
            string file = Path.Combine(stubFolder, "output-" + Guid.NewGuid().ToString("N") + ".png");
            File.WriteAllBytes(file, bytes);
            Environment.SetEnvironmentVariable(StubSourceVariable, file);
            return file;
        }

        [Test]
        public void MissingOxipngIsReportedAndNothingChanges()
        {
            string missing = Path.Combine(stubFolder, "no-such-oxipng.exe");
            UMAOxipng.ConfiguredPath = missing;
            UMAOxipng.Status status = UMAOxipng.GetStatus(refresh: true);
            Assert.That(status.Available, Is.False);
            Assert.That(status.Problem, Does.Contain("not found").And.Contain(missing));

            byte[] original = Encode(Pixels(32, 32, 1), 32, 32, TextureFormat.RGBA32);
            string guid = CreatePng("tex", original);
            List<UMAOxipng.Result> results = UMAOxipng.Recompress(new[] { guid }, new UMAOxipng.Options());
            Assert.That(results.Single().Failed, Is.True);
            Assert.That(results.Single().Message, Does.Contain("not found"));
            Assert.That(File.ReadAllBytes(AssetDatabase.GUIDToAssetPath(guid)), Is.EqualTo(original));
        }

        [Test]
        public void AProgramThatIsNotOxipngIsNotUsed()
        {
            UseStub(versionLine: "something else 1.0");
            UMAOxipng.Status status = UMAOxipng.GetStatus(refresh: true);
            Assert.That(status.Available, Is.False);
            Assert.That(status.Problem, Does.Contain("did not answer like Oxipng"));
        }

        [Test]
        public void ArgumentsKeepTransparentPixelsAndWriteToATemporaryFile()
        {
            string arguments = UMAOxipng.BuildArguments(new UMAOxipng.Options { Level = UMAOxipng.MaxLevel, Zopfli = true, StripMetadata = true }, @"C:\a b\in.png", @"C:\t\out.png");
            Assert.That(arguments, Is.EqualTo("-o max --zopfli --strip safe --out \"C:\\t\\out.png\" \"C:\\a b\\in.png\""));
            Assert.That(arguments, Does.Not.Contain("--alpha"), "--alpha changes the color under zero alpha, where UMA can keep data.");
            Assert.That(UMAOxipng.BuildArguments(new UMAOxipng.Options { Level = 2, StripMetadata = false }, "i", "o"), Is.EqualTo("-o 2 --out \"o\" \"i\""));
        }

        [Test]
        public void SmallerIdenticalResultReplacesTheFileAndKeepsGuidAndSettings()
        {
            UseStub();
            Assert.That(UMAOxipng.GetStatus(refresh: true).Available, Is.True, UMAOxipng.GetStatus().Problem);
            Assert.That(UMAOxipng.GetStatus().Version, Is.EqualTo("oxipng 9.9.9-stub"));

            Color32[] pixels = Pixels(64, 64, 2);
            byte[] rgba = Encode(pixels, 64, 64, TextureFormat.RGBA32);
            byte[] rgb = Encode(pixels, 64, 64, TextureFormat.RGB24); // Same pixels without the opaque alpha: what Oxipng does.
            Assume.That(rgb.Length, Is.LessThan(rgba.Length));
            string guid = CreatePng("tex", rgba);
            string path = AssetDatabase.GUIDToAssetPath(guid);
            StubOutput(rgb);

            UMAOxipng.Result result = UMAOxipng.Recompress(new[] { guid }, new UMAOxipng.Options()).Single();
            Assert.That(result.Recompressed, Is.True, result.Message);
            Assert.That(result.BytesBefore, Is.EqualTo(rgba.Length));
            Assert.That(result.BytesAfter, Is.EqualTo(rgb.Length));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(rgb));
            Assert.That(AssetDatabase.GUIDToAssetPath(guid), Is.EqualTo(path));
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            Assert.That(importer.sRGBTexture, Is.False);
            Assert.That(importer.maxTextureSize, Is.EqualTo(256));
            Assert.That(Directory.GetFiles(Path.GetTempPath(), "uma-oxipng-*.png"), Is.Empty, "Temporary files are removed.");
        }

        [Test]
        public void SeveralFilesAtOnceAreAllRecompressedAndShareTheThreads()
        {
            UseStub();
            Color32[] pixels = Pixels(64, 64, 5);
            byte[] rgba = Encode(pixels, 64, 64, TextureFormat.RGBA32);
            byte[] rgb = Encode(pixels, 64, 64, TextureFormat.RGB24);
            Assume.That(rgb.Length, Is.LessThan(rgba.Length));
            var guids = Enumerable.Range(0, 7).Select(i => CreatePng("tex" + i, rgba)).ToList();
            guids.Insert(3, AssetDatabase.AssetPathToGUID(folder)); // not a PNG: skipped between the others
            StubOutput(rgb);

            var options = new UMAOxipng.Options { Parallel = 3 };
            List<UMAOxipng.Result> results = UMAOxipng.Recompress(guids, options);
            Assert.That(results.Select(r => r.Guid), Is.EqualTo(guids), "One result per file, in the order given.");
            Assert.That(results.Count(r => r.Recompressed), Is.EqualTo(7), string.Join("\n", results.Select(r => r.Message)));
            Assert.That(results[3].Message, Does.StartWith("Skipped"));
            foreach (string guid in guids.Where((g, i) => i != 3))
                Assert.That(File.ReadAllBytes(AssetDatabase.GUIDToAssetPath(guid)), Is.EqualTo(rgb));
            Assert.That(Directory.GetFiles(Path.GetTempPath(), "uma-oxipng-*.png"), Is.Empty, "Temporary files are removed.");

            int threads = Math.Max(1, Environment.ProcessorCount / 3);
            Assert.That(UMAOxipng.BuildArguments(options, "i", "o"), Is.EqualTo($"-o 4 --strip safe -t {threads} --out \"o\" \"i\""));
            Assert.That(UMAOxipng.BuildArguments(new UMAOxipng.Options { Parallel = 1 }, "i", "o"), Does.Not.Contain("-t "), "One process keeps Oxipng's own thread count.");
            Assert.That(UMAOxipng.BuildArguments(new UMAOxipng.Options { Parallel = 500 }, "i", "o"),
                Does.Contain("-t " + Math.Max(1, Environment.ProcessorCount / UMAOxipng.MaxParallel) + " "), "Clamped to the maximum.");
        }

        [Test]
        public void DifferentPixelsOrALargerFileKeepTheOriginal()
        {
            UseStub();
            Color32[] pixels = Pixels(64, 64, 3);
            byte[] original = Encode(pixels, 64, 64, TextureFormat.RGBA32);
            string guid = CreatePng("tex", original);
            string path = AssetDatabase.GUIDToAssetPath(guid);

            // Smaller, but one pixel is different.
            Color32[] changed = (Color32[])pixels.Clone();
            changed[100].r ^= 1;
            StubOutput(Encode(changed, 64, 64, TextureFormat.RGB24));
            UMAOxipng.Result result = UMAOxipng.Recompress(new[] { guid }, new UMAOxipng.Options()).Single();
            Assert.That(result.Recompressed, Is.False);
            Assert.That(result.Failed, Is.True);
            Assert.That(result.Message, Does.Contain("decodes differently"));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));

            // Not smaller.
            StubOutput(original.Concat(new byte[16]).ToArray());
            result = UMAOxipng.Recompress(new[] { guid }, new UMAOxipng.Options()).Single();
            Assert.That(result.Recompressed || result.Failed, Is.False, result.Message);
            Assert.That(result.Message, Does.StartWith("Unchanged"));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
        }

        [Test]
        public void OnlyWritablePngFilesAreRecompressed()
        {
            string png = CreatePng("tex", Encode(Pixels(8, 8, 4), 8, 8, TextureFormat.RGBA32));
            Assert.That(UMAOxipng.GetSkipReason(AssetDatabase.GUIDToAssetPath(png)), Is.Null);
            string tga = folder + "/tex2.tga";
            var texture = new Texture2D(8, 8, TextureFormat.RGBA32, false);
            File.WriteAllBytes(tga, texture.EncodeToTGA());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(tga, ImportAssetOptions.ForceSynchronousImport);
            Assert.That(UMAOxipng.GetSkipReason(tga), Does.Contain("not a PNG"));
            Assert.That(UMAOxipng.GetSkipReason("Packages/com.example/tex.png"), Is.Not.Null);
        }
    }
}
#endif
