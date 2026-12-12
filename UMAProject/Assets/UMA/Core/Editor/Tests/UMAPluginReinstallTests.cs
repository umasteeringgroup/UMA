#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using NUnit.Framework;
using UMA.Editors.PackageSupport;

namespace UMA.Editors.Tests
{
    public sealed class UMAPluginReinstallTests
    {
        private string root;
        private string asset;
        private UMAContentManifest baseline;

        [SetUp]
        public void SetUp()
        {
            root = "Library/UMA/ReinstallTests/" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(root);
            asset = root + "/Content.txt";
            File.WriteAllText(asset, "original content");
            File.WriteAllText(asset + ".meta", "original importer");
            baseline = Manifest(Record(asset));
        }

        [TearDown]
        public void TearDown()
        {
            string parent = Path.GetFullPath("Library/UMA/ReinstallTests") + Path.DirectorySeparatorChar;
            if (root != null && Path.GetFullPath(root).StartsWith(parent, StringComparison.OrdinalIgnoreCase) && Directory.Exists(root))
                Directory.Delete(root, true);
        }

        [Test]
        public void BackupRotationKeepsTheNewContentAndRootMetadataTogether()
        {
            string current = CreateBackupPair("Current", "current");
            string previous = CreateBackupPair("Previous", "previous");
            PreserveBackupPair(current, previous, null);
            Assert.That(File.ReadAllText(previous + "/Content.txt"), Is.EqualTo("current"));
            Assert.That(File.ReadAllText(previous + ".root.meta"), Is.EqualTo("current root identity"));
            Assert.That(Directory.Exists(current), Is.False);
            Assert.That(File.Exists(current + ".root.meta"), Is.False);
            Assert.That(Directory.GetDirectories(root, "Previous.retired-*"), Is.Empty);
        }

        [Test]
        public void FailedBackupPromotionRestoresPreviousBackupAndRetainsCurrentBackup()
        {
            string current = CreateBackupPair("Current", "current");
            string previous = CreateBackupPair("Previous", "previous");
            var exception = Assert.Throws<TargetInvocationException>(() => PreserveBackupPair(current, previous, (source, destination) =>
            {
                if (source == current) throw new IOException("Current backup cannot be moved");
                Directory.Move(source, destination);
            }));
            Assert.That(exception.InnerException, Is.TypeOf<IOException>());
            Assert.That(File.ReadAllText(previous + "/Content.txt"), Is.EqualTo("previous"));
            Assert.That(File.ReadAllText(previous + ".root.meta"), Is.EqualTo("previous root identity"));
            Assert.That(File.ReadAllText(current + "/Content.txt"), Is.EqualTo("current"));
            Assert.That(File.ReadAllText(current + ".root.meta"), Is.EqualTo("current root identity"));
        }

        private string CreateBackupPair(string name, string content)
        {
            string path = Path.Combine(root, name);
            Directory.CreateDirectory(path);
            File.WriteAllText(path + "/Content.txt", content);
            File.WriteAllText(path + ".root.meta", content + " root identity");
            return path;
        }

        private static void PreserveBackupPair(string current, string previous, Action<string, string> move) =>
            typeof(UMAContentPackageInstaller).GetMethod("PreserveBackupPair", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { current, previous, move });

        [TestCase(false)]
        public void RebuiltContentMatchingLocalEditsIsNotAConflict(bool importer)
        {
            File.WriteAllText(asset + (importer ? ".meta" : ""), "rebuilt content");
            Assert.That(Conflicts(Manifest(Record(asset))), Is.Empty);
            Assert.That(Conflicts(baseline), Has.Count.EqualTo(1), "The installed baseline must still detect local changes.");
        }

        [TestCase(false)]
        public void EditsAfterBuildingStillRequireConflictProtection(bool importer)
        {
            File.WriteAllText(asset, "built revision");
            var incoming = Manifest(Record(asset));
            File.WriteAllText(asset + (importer ? ".meta" : ""), "unsaved to package");
            Assert.That(Conflicts(incoming), Is.Not.Empty);
        }

        [Test]
        public void NewlyPackagedFileAlreadyPresentIsNotAConflict()
        {
            string added = root + "/Added.txt";
            File.WriteAllText(added, "new packaged content");
            File.WriteAllText(added + ".meta", "new importer");
            var incoming = Manifest(Record(asset), Record(added));
            Assert.That(Conflicts(incoming), Is.Empty);
            File.WriteAllText(added, "divergent local content");
            Assert.That(Conflicts(incoming), Is.Not.Empty);
        }

        [Test]
        public void DeletedManagedFilesRemainConflicts()
        {
            File.Delete(asset);
            Assert.That(Conflicts(baseline), Does.Contain(asset + " (deleted)"));
        }

        [Test]
        public void ModifiedManagedFolderMetadataRemainsAConflict()
        {
            Directory.CreateDirectory(root + "/Managed");
            File.WriteAllText(root + "/Managed.meta", "original folder");
            baseline = Manifest(Record(asset), Record(root + "/Managed"));
            File.WriteAllText(root + "/Managed.meta", "modified folder");
            Assert.That(Conflicts(baseline), Does.Contain(root + "/Managed.meta (modified or deleted)"));
        }

        [Test]
        public void ReinstallPreservesUnownedEmptyFoldersAndTheirMetadata()
        {
            string backup = Path.GetFullPath(root + "/Backup");
            string destination = Path.GetFullPath(root + "/Destination");
            Directory.CreateDirectory(backup + "/Empty/Nested");
            File.WriteAllText(backup + "/Empty.meta", "keep folder identity");
            File.WriteAllText(backup + "/Empty/Nested.meta", "keep nested identity");
            var manifest = new UMAContentManifest { ownedPaths = Array.Empty<string>() };
            typeof(UMAContentPackageInstaller).GetMethod("RestoreUnownedPluginFiles", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { UMAContentKind.Uma2, manifest, manifest, backup, destination, false });
            Assert.That(Directory.Exists(destination + "/Empty/Nested"), Is.True);
            Assert.That(File.ReadAllText(destination + "/Empty.meta"), Is.EqualTo("keep folder identity"));
            Assert.That(File.ReadAllText(destination + "/Empty/Nested.meta"), Is.EqualTo("keep nested identity"));
        }

        [TestCase(UMAContentKind.Uma3, true)]
        [TestCase(UMAContentKind.Uma2, false)]
        [TestCase(UMAContentKind.Uma2, true)]
        [TestCase(UMAContentKind.Dismemberment, false)]
        [TestCase(UMAContentKind.Dismemberment, true)]
        [TestCase(UMAContentKind.HairCards, false)]
        [TestCase(UMAContentKind.HairCards, true)]
        [TestCase(UMAContentKind.ClothesDesigner, false)]
        [TestCase(UMAContentKind.ClothesDesigner, true)]
        [TestCase(UMAContentKind.OverlayPainter, false)]
        [TestCase(UMAContentKind.OverlayPainter, true)]
        public void ReplacementOptionControlsExtraFilesAndPreservesNestedCompanions(UMAContentKind kind, bool removeExtras)
        {
            string backup = Path.GetFullPath(root + "/Backup");
            string destination = Path.GetFullPath(root + "/Destination");
            Directory.CreateDirectory(backup + "/Extra");
            File.WriteAllText(backup + "/Packaged.txt", "old packaged file");
            File.WriteAllText(backup + "/Extra/Custom.txt", "extra user content");
            File.WriteAllText(backup + "/Extra.meta", "extra folder identity");
            string packageRoot = UMAContentCatalog.Root(kind);
            var manifest = new UMAContentManifest { ownedPaths = new[] { packageRoot + "/Packaged.txt" } };
            var folders = UMAContentCatalog.Companions(kind)
                .Select(child => UMAContentCatalog.Root(child).Substring(packageRoot.Length + 1)).ToList();
            if (kind == UMAContentKind.HairCards) folders.Add("Editor/Tests");
            foreach (string folder in folders)
            {
                Directory.CreateDirectory(backup + "/" + folder);
                File.WriteAllText(backup + "/" + folder + ".meta", folder + " identity");
                File.WriteAllText(backup + "/" + folder + "/Custom.txt", folder + " local edit");
                File.WriteAllText(backup + "/" + folder + "/UMAContentManifest.json", "baseline");
                // Old parent manifests can still list files now owned by a companion.
                manifest.ownedPaths = manifest.ownedPaths.Append(packageRoot + "/" + folder + "/Custom.txt").ToArray();
            }
            if (UMAContentCatalog.IsPlugin(kind))
            {
                const string guid = "0123456789abcdef0123456789abcdef";
                const string source = "/Installed.cs";
                File.WriteAllText(backup + source, "previous valid source");
                File.WriteAllText(backup + source + ".meta", "guid: " + guid);
                var incoming = Manifest(new UMAContentManifestAsset { path = packageRoot + source, guid = guid, bytes = 123 });
                incoming.ownedPaths = new[] { packageRoot + source, packageRoot + "/Packaged.txt" };
                foreach (string path in Directory.GetFiles(backup, "*", SearchOption.AllDirectories))
                {
                    var copy = destination + path.Substring(backup.Length);
                    Directory.CreateDirectory(Path.GetDirectoryName(copy));
                    File.Copy(path, copy);
                }
                typeof(UMAContentPackageInstaller).GetMethod("PreparePluginReplacement", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { kind, manifest, incoming, destination, removeExtras });
                // A restart before Unity imports the new package must still be able to compile.
                Assert.That(File.ReadAllText(destination + source), Is.EqualTo("previous valid source"));
                Assert.That(File.ReadAllText(destination + source + ".meta"), Is.EqualTo("guid: " + guid));
            }
            else
            {
                typeof(UMAContentPackageInstaller).GetMethod("RestoreUnownedPluginFiles", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { kind, manifest, manifest, backup, destination, removeExtras });
            }
            Assert.That(File.Exists(destination + "/Packaged.txt"), Is.False, "The import must supply packaged files.");
            Assert.That(File.Exists(destination + "/Extra/Custom.txt"), Is.EqualTo(!removeExtras));
            Assert.That(File.Exists(destination + "/Extra.meta"), Is.EqualTo(!removeExtras));
            Assert.That(File.ReadAllText(backup + "/Extra/Custom.txt"), Is.EqualTo("extra user content"), "Recovery backup must remain intact.");
            foreach (string folder in folders)
            {
                Assert.That(File.ReadAllText(destination + "/" + folder + ".meta"), Is.EqualTo(folder + " identity"));
                Assert.That(File.ReadAllText(destination + "/" + folder + "/Custom.txt"), Is.EqualTo(folder + " local edit"));
                Assert.That(File.ReadAllText(destination + "/" + folder + "/UMAContentManifest.json"), Is.EqualTo("baseline"));
            }
        }

        private List<string> Conflicts(UMAContentManifest incoming)
        {
            object result = typeof(UMAContentPackageInstaller).GetMethod("AnalyzeLocalFiles", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { root, root + "/UMAContentManifest.json", incoming, baseline, null });
            return (List<string>)result.GetType().GetField("conflicts").GetValue(result);
        }

        private static UMAContentManifest Manifest(params UMAContentManifestAsset[] assets)
            => new UMAContentManifest { assets = assets };

        private static UMAContentManifestAsset Record(string path) => new UMAContentManifestAsset
        {
            path = path, guid = "0123456789abcdef0123456789abcdef",
            bytes = File.Exists(path) ? new FileInfo(path).Length : 0,
            sha256 = File.Exists(path) ? Hash(path) : "",
            metaBytes = new FileInfo(path + ".meta").Length, metaSha256 = Hash(path + ".meta")
        };

        private static string Hash(string path)
        {
            using var sha = SHA256.Create();
            using var input = File.OpenRead(path);
            return string.Concat(sha.ComputeHash(input).Select(b => b.ToString("x2")));
        }
    }
}
#endif
