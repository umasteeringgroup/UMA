#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace UMA.HairCards.Editor.Tests
{
    /// <summary>Simple / Advanced mode. Every test runs on the session-only override, so the
    /// maintainer's saved preference is never read for the result or written.</summary>
    public sealed class HairSimpleModeTests
    {
        private bool? overrideBefore;
        private bool suspendedBefore;
        private HairGroomAsset groom;

        [SetUp]
        public void SetUp()
        {
            overrideBefore = HairEditorPreferences.SimpleModeOverride;
            suspendedBefore = HairEditorPreferences.Suspended;
            HairEditorPreferences.Suspended = true;
            HairEditorPreferences.SimpleModeOverride = true;
            groom = ScriptableObject.CreateInstance<HairGroomAsset>();
            groom.EnsureIntegrity();
        }

        [TearDown]
        public void TearDown()
        {
            if (groom != null) UnityEngine.Object.DestroyImmediate(groom);
            HairEditorPreferences.SimpleModeOverride = overrideBefore;
            HairEditorPreferences.Suspended = suspendedBefore;
        }

        private static void SetMode(bool simple) => HairEditorPreferences.SimpleModeOverride = simple;

        [Test]
        public void DefaultIsSimpleWhenNothingIsSaved()
        {
            Assert.That(HairEditorPreferences.ResolveSimpleMode(null), Is.True, "A user who never chose gets Simple.");
            Assert.That(HairEditorPreferences.ResolveSimpleMode("simple"), Is.True);
            Assert.That(HairEditorPreferences.ResolveSimpleMode("advanced"), Is.False);

            // The real accessor with the key absent. Only the in-memory list is changed and it is
            // put back exactly (same value, same position); nothing is written to UserSettings.
            KeyValuePair<int, string> saved = HairEditorPreferences.CaptureSimpleModeEntry();
            try
            {
                HairEditorPreferences.SimpleModeOverride = null;
                HairEditorPreferences.ForgetSimpleModeInMemory();
                Assert.That(HairEditorPreferences.CaptureSimpleModeEntry().Value, Is.Null);
                Assert.That(HairEditorPreferences.SimpleMode, Is.True);
            }
            finally
            {
                HairEditorPreferences.RestoreSimpleModeEntryInMemory(saved);
                HairEditorPreferences.SimpleModeOverride = true;
            }
            KeyValuePair<int, string> after = HairEditorPreferences.CaptureSimpleModeEntry();
            Assert.That(after.Key, Is.EqualTo(saved.Key));
            Assert.That(after.Value, Is.EqualTo(saved.Value));
        }

        [Test]
        public void ActiveHiddenToolStaysVisible()
        {
            SetMode(true);
            HairSceneTool[] flowGroup = { HairSceneTool.Helper, HairSceneTool.DrawFlow, HairSceneTool.EditFlow };
            Assert.That(HairSimpleMode.IsToolVisible(HairSceneTool.Freeze, HairSceneTool.Freeze), Is.True);
            Assert.That(HairSimpleMode.IsToolVisible(HairSceneTool.Freeze, HairSceneTool.Comb), Is.False);
            Assert.That(HairSimpleMode.VisibleToolCount(flowGroup, HairSceneTool.Comb), Is.EqualTo(0), "An all-hidden group is skipped.");
            Assert.That(HairSimpleMode.VisibleToolCount(flowGroup, HairSceneTool.EditFlow), Is.EqualTo(1), "The active hidden tool keeps its button.");
            var groups = new[] { new[] { HairSceneTool.Select }, flowGroup };
            Assert.That(HairSimpleMode.VisibleGroupCount(groups, HairSceneTool.Select), Is.EqualTo(1));
            Assert.That(HairSimpleMode.VisibleGroupCount(groups, HairSceneTool.Helper), Is.EqualTo(2));
        }
    }
}
#endif
