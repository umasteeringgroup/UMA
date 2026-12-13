using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UMA.Editors.PackageSupport;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// Every plugin and companion package installs under the UMA folder. The packages that earlier releases put
    /// somewhere else keep that location as their <see cref="UMAContentCatalog.LegacyRoot"/>, so the installer can
    /// move an existing copy there.
    /// </summary>
    public sealed class UMAPluginLocationTests
    {
        [Test]
        public void EveryPluginInstallsUnderTheUmaFolder()
        {
            foreach (UMAContentKind kind in UMAContentCatalog.Plugins)
                Assert.That(UMAContentCatalog.Root(kind).StartsWith(UMAPathUtility.LegacyInstallRoot + "/"), Is.True,
                    kind + " installs at " + UMAContentCatalog.Root(kind));
        }

        [Test]
        public void MovedPackagesKeepTheirEarlierLocations()
        {
            Assert.That(UMAContentCatalog.Root(UMAContentKind.Uma2), Is.EqualTo("Assets/UMA/UMA2"));
            Assert.That(UMAContentCatalog.Root(UMAContentKind.Uma2CompatibilityExamples), Is.EqualTo("Assets/UMA/UMA2/Samples"));
            Assert.That(UMAContentCatalog.Root(UMAContentKind.Uma2CompatibilityTests), Is.EqualTo("Assets/UMA/UMA2/Tests"));
            Assert.That(UMAContentCatalog.Root(UMAContentKind.HairCardsExamples), Is.EqualTo("Assets/UMA/HairCards/Samples"));
            Assert.That(UMAContentCatalog.Root(UMAContentKind.Uma2), Is.EqualTo(UMAPathUtility.Uma2ContentRoot));

            Assert.That(UMAContentCatalog.LegacyRoot(UMAContentKind.Uma2), Is.EqualTo("Assets/UMA2"));
            Assert.That(UMAContentCatalog.LegacyRoot(UMAContentKind.Uma2CompatibilityExamples), Is.EqualTo("Assets/UMA2CompatibilityExamples"));
            Assert.That(UMAContentCatalog.LegacyRoot(UMAContentKind.Uma2CompatibilityTests), Is.EqualTo("Assets/UMA2CompatibilityTests"));
            Assert.That(UMAContentCatalog.LegacyRoot(UMAContentKind.HairCardsExamples), Is.EqualTo("Assets/UMAProjectData/HairCards/Examples"));
        }

        [Test]
        public void NestedCompanionFoldersAreNotOwnedByTheParent()
        {
            foreach (UMAContentKind companion in UMAContentCatalog.Companions(UMAContentKind.Uma2))
            {
                string file = UMAContentCatalog.Root(companion) + "/README.md";
                Assert.That(UMAContentCatalog.OwnsPluginPath(UMAContentKind.Uma2, file), Is.False, file);
                Assert.That(UMAContentCatalog.IsCompanionPath(UMAContentKind.Uma2, file), Is.True, file);
            }
            Assert.That(UMAContentCatalog.OwnsPluginPath(UMAContentKind.Uma2, "Assets/UMA/UMA2/UMA2.Content.asmdef"), Is.True);
            Assert.That(UMAContentCatalog.OwnsPluginPath(UMAContentKind.HairCards, "Assets/UMA/HairCards/Samples/README.md"), Is.False);
        }

        [Test]
        public void OnlyCompanionsNestUnderTheirDeclaredParent()
        {
            var roots = UMAContentCatalog.Plugins.ToDictionary(kind => kind, UMAContentCatalog.Root);
            foreach (var a in roots)
            foreach (var b in roots)
            {
                if (a.Key == b.Key) continue;
                Assert.That(a.Value, Is.Not.EqualTo(b.Value), a.Key + " and " + b.Key);
                // A companion may live inside its parent; no other package may.
                if (UMAContentCatalog.ParentPlugin(b.Key) == a.Key) continue;
                Assert.That(b.Value.StartsWith(a.Value + "/"), Is.False, b.Key + " is inside " + a.Key);
            }
        }

        [Test]
        public void EveryChildOwnsOnlyItsNestedPayloadAndHasAUniqueRoot()
        {
            var children = UMAContentCatalog.Plugins.Where(k => UMAContentCatalog.ParentPlugin(k).HasValue).ToArray();
            Assert.That(children.Length, Is.EqualTo(10));
            foreach (var kind in children)
            {
                var parent = UMAContentCatalog.ParentPlugin(kind).Value;
                string root = UMAContentCatalog.Root(kind);
                Assert.That(root, Is.EqualTo(UMAContentCatalog.Root(parent) +
                    (UMAContentCatalog.IsTests(kind) ? "/Tests" : "/Samples")));
                foreach (string path in new[] { root, root + ".meta", root + "/nested/file", UMAContentCatalog.ManifestPath(kind) })
                {
                    Assert.That(UMAContentCatalog.OwnsPluginPath(parent, path), Is.False, path);
                    Assert.That(UMAContentCatalog.IsCompanionPath(parent, path), Is.True, path);
                }
                Assert.That(UMAContentCatalog.OwnsPluginPath(parent, root + "Extra/info"), Is.True);
                foreach (string file in UMAContentCatalog.PluginRequiredPaths(kind))
                    CollectionAssert.AreEqual(new[] { kind }, UMAContentCatalog.Plugins.Where(k => UMAContentCatalog.OwnsPluginPath(k, file)));
            }
        }

        [Test]
        public void MigrationRecognizesOnlyTheMatchingFormerPaths()
        {
            foreach (var kind in UMAContentCatalog.Plugins)
            foreach (var old in UMAContentCatalog.LegacyRoots(kind))
            {
                string target = UMAContentCatalog.Root(kind) + "/file.asset";
                Assert.IsTrue(UMAContentCatalog.MatchesPreviousPath(kind, target, old + "/file.asset"), old);
                Assert.IsFalse(UMAContentCatalog.MatchesPreviousPath(kind, target, old + "/other.asset"));
                Assert.IsFalse(UMAContentCatalog.MatchesPreviousPath(kind, target, old + "Other/file.asset"));
            }
            var examples = UMAContentKind.OverlayPainterExamples;
            string root = UMAContentCatalog.Root(examples);
            Assert.IsTrue(UMAContentCatalog.MatchesPreviousPath(examples, root + "/SlotMask/SlotMaskExample.asset", root + "/SlotMaskExample.asset"));
            Assert.IsTrue(UMAContentCatalog.MatchesPreviousPath(examples, root + "/Documents/a", "Assets/UMA/OverlayPainterExamples/Samples/a"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PluginGitMarkerIsProtectedButProjectMarkerIsAllowed(bool directory)
        {
            var project = Directory.CreateDirectory("Library/UMA/LayoutTests/" + Guid.NewGuid().ToString("N"));
            try
            {
                project.CreateSubdirectory(".git");
                var plugin = project.CreateSubdirectory("Assets/UMA/Plugin");
                Assert.IsFalse(UMAContentPackageInstaller.IsWorkingTree(plugin.FullName));
                if (directory) plugin.CreateSubdirectory(".git");
                else File.WriteAllText(Path.Combine(plugin.FullName, ".git"), "gitdir: fixture");
                Assert.IsTrue(UMAContentPackageInstaller.IsWorkingTree(plugin.FullName));
            }
            finally { project.Delete(true); }
        }
    }
}
