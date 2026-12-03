using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;
using UMA.Editors.PackageSupport;

namespace UMA.Editors.Tests
{
    public sealed class UMAPluginPackageValidationTests
    {
        // Unity does not import a folder whose name ends in "~", so the fixture never reaches the asset database.
        private const string Root = "Assets/__UMAPluginValidationTests~";
        private const UMAContentKind Kind = UMAContentKind.OverlayPainter;
        private readonly List<UMAContentManifestAsset> assets = new();

        [SetUp]
        public void SetUp()
        {
            assets.Clear();
            if (Directory.Exists(Root)) Directory.Delete(Root, true);
            Directory.CreateDirectory(Root);
            AddFolder("Editor", "11111111111111111111111111111111");
            AddFile("Editor/Tool.cs", "class Tool {}", "22222222222222222222222222222222");
            AddFile("Readme.md", "read me", "33333333333333333333333333333333");
            AddFile("Editor/Icon.txt", "icon", "44444444444444444444444444444444");
            File.WriteAllText(Root + "/" + UMAContentCatalog.ManifestFileName, "{}");
            File.WriteAllText(Root + "/" + UMAContentCatalog.ManifestFileName + ".meta", "guid: 55555555555555555555555555555555\n");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(Root)) Directory.Delete(Root, true);
        }

        [Test]
        public void UnchangedFilesMatchThePackage()
        {
            var result = Compare();
            Assert.That(result.Checked, Is.True);
            Assert.That(result.Matches, Is.True, UMAPluginPackageValidation.BuildReport(new[] { result }));
            Assert.That(result.PackagedCount, Is.EqualTo(4));
            Assert.That(result.ExtraFiles, Is.Empty, "The manifest and the .meta files are not extra files.");
            Assert.That(result.Summary, Is.EqualTo("4 packaged items match"));
        }

        [Test]
        public void EachKindOfChangeIsReportedOnce()
        {
            File.WriteAllText(Root + "/Editor/Tool.cs", "class Tool { int edited; }");
            File.Delete(Root + "/Readme.md");
            File.Delete(Root + "/Readme.md.meta");
            File.AppendAllText(Root + "/Editor/Icon.txt.meta", "userData: changed\n");

            var result = Compare();
            Assert.That(result.Matches, Is.False);
            Assert.That(Issues(result), Is.EquivalentTo(new[]
            {
                Root + "/Editor/Tool.cs=Modified",
                Root + "/Readme.md=Missing",
                Root + "/Editor/Icon.txt=ImportSettingsModified"
            }));
            Assert.That(result.DifferingCount, Is.EqualTo(3));
            Assert.That(result.Summary, Is.EqualTo("3 of 4 packaged items differ"));
        }

        [Test]
        public void MetaChangesTellGuidLossFromImportSettings()
        {
            File.WriteAllText(Root + "/Editor/Tool.cs.meta", "fileFormatVersion: 2\nguid: 99999999999999999999999999999999\n");
            File.Delete(Root + "/Readme.md.meta");
            File.Delete(Root + "/Editor.meta");

            Assert.That(Issues(Compare()), Is.EquivalentTo(new[]
            {
                Root + "/Editor/Tool.cs=GuidChanged",
                Root + "/Readme.md=ImportSettingsMissing",
                Root + "/Editor=ImportSettingsMissing"
            }));
        }

        [Test]
        public void ExtraFilesAreListedWithoutFailingValidation()
        {
            Directory.CreateDirectory(Root + "/Editor/Mine");
            File.WriteAllText(Root + "/Editor/Mine/Added.cs", "class Added {}");
            File.WriteAllText(Root + "/Editor/Mine/Added.cs.meta", "guid: 66666666666666666666666666666666\n");
            Directory.CreateDirectory(Root + "/Samples");
            File.WriteAllText(Root + "/Samples/Companion.txt", "belongs to a companion package");
            Directory.CreateDirectory(Root + "/Hidden~");
            File.WriteAllText(Root + "/Hidden~/Ignored.txt", "Unity does not import this");
            File.WriteAllText(Root + "/.gitignore", "*");

            var result = UMAPluginPackageValidation.Compare(Kind, Manifest(), Root,
                path => !path.StartsWith(Root + "/Samples/", StringComparison.Ordinal));
            Assert.That(result.Matches, Is.True);
            Assert.That(result.ExtraFiles, Is.EqualTo(new[] { Root + "/Editor/Mine/Added.cs" }));
            Assert.That(result.Summary, Is.EqualTo("4 packaged items match; 1 extra file not from the package"));
        }

        private UMAPluginValidationResult Compare() => UMAPluginPackageValidation.Compare(Kind, Manifest(), Root);

        private UMAContentManifest Manifest() => new UMAContentManifest
        {
            contentId = UMAContentCatalog.Id(Kind), contentVersion = "3.1.7", umaVersion = "3.1.7", installRoot = Root,
            assets = assets.ToArray()
        };

        private static string[] Issues(UMAPluginValidationResult result) =>
            result.Differences.Select(difference => difference.Path + "=" + difference.Issue).ToArray();

        private void AddFolder(string relative, string guid)
        {
            Directory.CreateDirectory(Root + "/" + relative);
            assets.Add(Record(relative, guid, false));
        }

        private void AddFile(string relative, string text, string guid)
        {
            File.WriteAllText(Root + "/" + relative, text);
            assets.Add(Record(relative, guid, true));
        }

        private static UMAContentManifestAsset Record(string relative, string guid, bool file)
        {
            string path = Root + "/" + relative;
            File.WriteAllText(path + ".meta", "fileFormatVersion: 2\nguid: " + guid + "\n");
            return new UMAContentManifestAsset
            {
                path = path, guid = guid,
                bytes = file ? new FileInfo(path).Length : 0, sha256 = file ? Hash(path) : "",
                metaBytes = new FileInfo(path + ".meta").Length, metaSha256 = Hash(path + ".meta")
            };
        }

        private static string Snapshot() => string.Join("\n", Directory.GetFiles(Root, "*", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(path => path + " " + Hash(path) + " " + File.GetLastWriteTimeUtc(path).Ticks));

        private static string Hash(string path)
        {
            using var sha = SHA256.Create();
            using var file = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
        }
    }
}
