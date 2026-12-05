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
            Assert.That(UMAContentCatalog.Root(UMAContentKind.Uma2CompatibilityExamples), Is.EqualTo("Assets/UMA/UMA2CompatibilityExamples"));
            Assert.That(UMAContentCatalog.Root(UMAContentKind.Uma2CompatibilityTests), Is.EqualTo("Assets/UMA/UMA2CompatibilityTests"));
            Assert.That(UMAContentCatalog.Root(UMAContentKind.HairCardsExamples), Is.EqualTo("Assets/UMA/HairCardsExamples"));
            Assert.That(UMAContentCatalog.Root(UMAContentKind.Uma2), Is.EqualTo(UMAPathUtility.Uma2ContentRoot));

            Assert.That(UMAContentCatalog.LegacyRoot(UMAContentKind.Uma2), Is.EqualTo("Assets/UMA2"));
            Assert.That(UMAContentCatalog.LegacyRoot(UMAContentKind.Uma2CompatibilityExamples), Is.EqualTo("Assets/UMA2CompatibilityExamples"));
            Assert.That(UMAContentCatalog.LegacyRoot(UMAContentKind.Uma2CompatibilityTests), Is.EqualTo("Assets/UMA2CompatibilityTests"));
            Assert.That(UMAContentCatalog.LegacyRoot(UMAContentKind.HairCardsExamples), Is.EqualTo("Assets/UMAProjectData/HairCards/Examples"));
        }

        [Test]
        public void SiblingCompanionFoldersAreNotOwnedByTheParent()
        {
            // Assets/UMA/UMA2 is a prefix of Assets/UMA/UMA2CompatibilityExamples as text, but not as a folder.
            foreach (UMAContentKind companion in UMAContentCatalog.Companions(UMAContentKind.Uma2))
            {
                string file = UMAContentCatalog.Root(companion) + "/README.md";
                Assert.That(UMAContentCatalog.OwnsPluginPath(UMAContentKind.Uma2, file), Is.False, file);
                Assert.That(UMAContentCatalog.IsCompanionPath(UMAContentKind.Uma2, file), Is.True, file);
            }
            Assert.That(UMAContentCatalog.OwnsPluginPath(UMAContentKind.Uma2, "Assets/UMA/UMA2/UMA2.Content.asmdef"), Is.True);
            Assert.That(UMAContentCatalog.OwnsPluginPath(UMAContentKind.HairCards, "Assets/UMA/HairCardsExamples/README.md"), Is.False);
        }

        [Test]
        public void NoTwoPackagesShareARootOrNestInEachOther()
        {
            var roots = UMAContentCatalog.Plugins.ToDictionary(kind => kind, UMAContentCatalog.Root);
            foreach (var a in roots)
            foreach (var b in roots)
            {
                if (a.Key == b.Key) continue;
                Assert.That(a.Value, Is.Not.EqualTo(b.Value), a.Key + " and " + b.Key);
                // A companion may live inside its parent (Dismemberment); no other package may.
                if (UMAContentCatalog.ParentPlugin(b.Key) == a.Key) continue;
                Assert.That(b.Value.StartsWith(a.Value + "/"), Is.False, b.Key + " is inside " + a.Key);
            }
        }
    }
}
