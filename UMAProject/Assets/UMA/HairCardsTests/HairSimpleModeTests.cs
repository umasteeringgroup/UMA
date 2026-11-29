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

        private static readonly HairSceneTool[] SimpleTools =
        {
            HairSceneTool.Select, HairSceneTool.PaintGrowth, HairSceneTool.Comb, HairSceneTool.Grab,
            HairSceneTool.Smooth, HairSceneTool.Length, HairSceneTool.Cut, HairSceneTool.Erase,
            HairSceneTool.EditCards
        };

        private static readonly HairModifierType[] SimpleModifiers =
        {
            HairModifierType.Length, HairModifierType.Gravity, HairModifierType.Wave, HairModifierType.Curl,
            HairModifierType.Noise, HairModifierType.Clump, HairModifierType.Smooth, HairModifierType.Lift,
            HairModifierType.Ringlets
        };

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
        public void ToolVisibilityListsInBothModes()
        {
            var all = (HairSceneTool[])Enum.GetValues(typeof(HairSceneTool));
            Assert.That(all.Length, Is.EqualTo(18));
            SetMode(true);
            Assert.That(all.Where(tool => HairSimpleMode.IsToolVisible(tool)), Is.EquivalentTo(SimpleTools));
            Assert.That(all.Where(tool => !HairSimpleMode.IsToolVisible(tool)), Is.EquivalentTo(new[]
            {
                HairSceneTool.PlaceGuide, HairSceneTool.DrawGuide, HairSceneTool.Width, HairSceneTool.Clump, HairSceneTool.Part,
                HairSceneTool.Freeze, HairSceneTool.Helper, HairSceneTool.DrawFlow, HairSceneTool.EditFlow
            }));
            Assert.That(HairSimpleMode.ToolbarHintButtons, Is.EqualTo(1));
            SetMode(false);
            Assert.That(all.All(tool => HairSimpleMode.IsToolVisible(tool)), Is.True);
            Assert.That(HairSimpleMode.ToolbarHintButtons, Is.EqualTo(0));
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

        [Test]
        public void ModifierOfferListsInBothModes()
        {
            var all = (HairModifierType[])Enum.GetValues(typeof(HairModifierType));
            SetMode(true);
            Assert.That(all.Where(HairSimpleMode.IsModifierOffered), Is.EquivalentTo(SimpleModifiers));
            SetMode(false);
            Assert.That(all.All(HairSimpleMode.IsModifierOffered), Is.True);

            HairGroup group = groom.Groups[0];
            HairSculptLayer layer = HairGroomCommands.AddSculptLayer(groom, group);
            var menu = new GenericMenu();
            SetMode(true);
            HairGroomNodeCommands.AddLayerModifierItems(null, group, layer, menu, "Modifier/");
            Assert.That(menu.GetItemCount(), Is.EqualTo(SimpleModifiers.Length + 2), "Simple modifiers, then a separator and the Advanced-mode hint.");
            menu = new GenericMenu();
            SetMode(false);
            HairGroomNodeCommands.AddLayerModifierItems(null, group, layer, menu, "Modifier/");
            Assert.That(menu.GetItemCount(), Is.EqualTo(all.Length - 1), "Every type except the legacy LOD reduction, no hint.");
        }

        [Test]
        public void ExistingHiddenModifierConstraintAndHelperStayVisible()
        {
            HairGroup group = groom.Groups[0];
            HairSculptLayer layer = HairGroomCommands.AddSculptLayer(groom, group);
            HairModifierSettings mirror = HairGroomCommands.AddModifier(groom, group, HairModifierType.Mirror, layer);
            Assert.That(mirror, Is.Not.Null);

            SetMode(true);
            IReadOnlyList<HairGroomNode> shown = HairSimpleMode.FilterOutlinerNodes(HairGroomNodes.Build(groom), null);
            Assert.That(shown.Any(node => node.Modifier == mirror), Is.True, "An existing modifier of a hidden type is always listed.");
            Assert.That(shown.Any(node => node.Kind == HairGroomNodeKind.Constraints), Is.False, "Empty Constraints branch is hidden in Simple mode.");
            Assert.That(shown.Any(node => node.Kind == HairGroomNodeKind.Helpers), Is.False, "Empty Shared Helpers branch is hidden in Simple mode.");
            string helpersKey = HairGroomNodes.Key(HairGroomNodeKind.Helpers);
            Assert.That(HairSimpleMode.FilterOutlinerNodes(HairGroomNodes.Build(groom), helpersKey).Any(node => node.Key == helpersKey), Is.True,
                "The selected row is never hidden.");

            HairHelper helper = HairGroomCommands.AddHelper(groom, HairHelperType.CurveRail, Vector3.zero);
            HairConstraintSettings constraint = HairGroomCommands.AddConstraint(groom, group, HairConstraintType.FollowCurve, helper);
            shown = HairSimpleMode.FilterOutlinerNodes(HairGroomNodes.Build(groom), null);
            Assert.That(shown.Any(node => node.Helper == helper), Is.True);
            Assert.That(shown.Any(node => node.Kind == HairGroomNodeKind.Helpers), Is.True);
            Assert.That(shown.Any(node => node.Constraint == constraint), Is.True);
            Assert.That(shown.Any(node => node.Kind == HairGroomNodeKind.Constraints), Is.True);

            SetMode(false);
            groom.SharedHelpers.Clear(); group.constraints.Clear();
            List<HairGroomNode> all = HairGroomNodes.Build(groom);
            Assert.That(HairSimpleMode.FilterOutlinerNodes(all, null).Count, Is.EqualTo(all.Count), "Advanced mode lists every row.");
        }

        [Test]
        public void AdvancedSectionsHideOnlyInSimpleModeAndWhenUnused()
        {
            SetMode(true);
            Assert.That(HairSimpleMode.ShowAdvancedSection(HairSimpleMode.OptimizeLodDetails), Is.False);
            Assert.That(HairSimpleMode.ShowAdvancedSection(HairSimpleMode.OptimizeLodDetails, true), Is.True, "In-use settings stay visible.");
            Assert.That(HairSimpleMode.ShowAdvancedSection("not.a.listed.section"), Is.True);
            foreach (string id in HairSimpleMode.HiddenSections) Assert.That(HairSimpleMode.ShowAdvancedSection(id), Is.False, id);
            var menu = new GenericMenu();
            HairGroomNodeCommands.AddHelperItems(null, menu, "Helper/");
            Assert.That(menu.GetItemCount(), Is.EqualTo(1), "Helper authoring is replaced by the Advanced-mode hint.");
            SetMode(false);
            foreach (string id in HairSimpleMode.HiddenSections) Assert.That(HairSimpleMode.ShowAdvancedSection(id), Is.True, id);
        }

        [Test]
        public void FlippingTheModeRaisesTheRefresh()
        {
            int raised = 0;
            Action count = () => raised++;
            HairEditorPreferences.SimpleModeChanged += count;
            try
            {
                SetMode(true);
                HairEditorPreferences.SimpleMode = false;
                Assert.That(HairSimpleMode.Enabled, Is.False);
                Assert.That(raised, Is.EqualTo(1));
                HairEditorPreferences.SimpleMode = false;
                Assert.That(raised, Is.EqualTo(1), "Setting the same value does not refresh.");
                HairEditorPreferences.SimpleMode = true;
                Assert.That(HairSimpleMode.Enabled, Is.True);
                Assert.That(raised, Is.EqualTo(2));
                Assert.That(HairEditorPreferences.SimpleModeOverride, Is.True, "With the override set, flips never write the saved preference.");
            }
            finally { HairEditorPreferences.SimpleModeChanged -= count; }
        }
    }
}
#endif
