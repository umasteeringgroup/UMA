#if UNITY_INCLUDE_TESTS
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace UMA.HairCards.Editor.Tests
{
    public sealed partial class HairCoreTests
    {
        [Test]
        public void BakeReferenceValidationBlocksOnlyIncompatibleReferencesUsedByTheOutput()
        {
            Material wrongType = new Material(Shader.Find("Standard"));
            OverlayDataAsset validOverlay = ScriptableObject.CreateInstance<OverlayDataAsset>();
            try
            {
                var settings = groom.BakeSettings;
                settings.umaMaterial = settings.overlayTemplate = settings.raceData = wrongType;
                settings.createOverlay = settings.createWardrobeRecipe = true;
                var report = new HairValidationReport();
                HairBakePipeline.ValidateBakeReferences(settings, report);
                Assert.That(report.ErrorCount, Is.EqualTo(3));
                Assert.That(report.issues.All(issue => issue.code == HairValidationCode.InvalidBakeReference
                    && issue.fixId == "edit-bake-settings"), Is.True);

                settings.createOverlay = settings.createWardrobeRecipe = false;
                report = new HairValidationReport();
                HairBakePipeline.ValidateBakeReferences(settings, report);
                Assert.That(report.CanBake, Is.True, "Unused UMA assignments must not block mesh-only output.");
                Assert.That(report.WarningCount, Is.EqualTo(3));
                Assert.That(settings.umaMaterial, Is.SameAs(wrongType));

                settings.createOverlay = true;
                settings.overlayTemplate = validOverlay;
                settings.raceData = null;
                report = new HairValidationReport();
                HairBakePipeline.ValidateBakeReferences(settings, report);
                Assert.That(report.CanBake, Is.True, "An existing overlay bypasses the standalone UMA Material setting.");
                Assert.That(report.WarningCount, Is.EqualTo(1));
            }
            finally { Object.DestroyImmediate(validOverlay); Object.DestroyImmediate(wrongType); }
        }

        [Test]
        public void ReleaseAndDryRunReportIncompatibleBakeReferencesBeforeWritingAssets()
        {
            Material wrongType = new Material(Shader.Find("Standard"));
            try
            {
                groom.BakeSettings.umaMaterial = wrongType;
                groom.BakeSettings.createOverlay = true;
                var release = HairBakePipeline.ValidateRelease(groom);
                Assert.That(release.issues.Any(issue => issue.code == HairValidationCode.InvalidBakeReference
                    && issue.severity == HairValidationSeverity.Error), Is.True);
                Assert.That(HairBakePipeline.DryRun(groom).validation.CanBake, Is.False);
                var bake = HairBakePipeline.Bake(groom);
                Assert.That(bake.succeeded, Is.False);
                Assert.That(bake.assets, Is.Empty);
                Assert.That(groom.BakeSettings.umaMaterial, Is.SameAs(wrongType));
            }
            finally { Object.DestroyImmediate(wrongType); }
        }
    }
}
#endif
