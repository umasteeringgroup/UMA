#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace UMA.HairCards.Editor.Tests
{
    public sealed partial class HairCoreTests
    {
        // Structure fingerprints (kind, key, parent, workflow step, depth; not labels) of the
        // packaged examples, captured before the outliner rewrite. Labels and presentation
        // may change; the node structure that selection, preferences and tests rely on may not.
        [TestCase("BraidedBun/BraidedBun_HairGroom", 121, 6031617313213036232UL)]
        public void OutlinerNodeStructureOfPackagedExamplesIsUnchanged(string name, int count, ulong fingerprint)
        {
            string path = "Assets/UMAProjectData/HairCards/Examples/" + name + ".asset";
            if (!File.Exists(path)) return; // Optional sample, but mandatory checks when installed.
            var example = AssetDatabase.LoadAssetAtPath<HairGroomAsset>(path);
            Assert.That(example, Is.Not.Null);
            var nodes = HairGroomNodes.Build(example);
            string listing = StructureListing(nodes);
            Assert.That(nodes.Count, Is.EqualTo(count), listing);
            Assert.That(Fingerprint(listing), Is.EqualTo(fingerprint), listing);
        }

        [Test]
        public void OutlinerNodesHaveExistingEarlierParentsAndUniqueKeys()
        {
            BuildEveryNodeKind();
            var nodes = HairGroomNodes.Build(groom);
            var seen = new HashSet<string>();
            foreach (var node in nodes)
            {
                Assert.That(seen.Add(node.Key), Is.True, "Duplicate key " + node.Key);
                if (node.ParentKey == null) { Assert.That(node.Depth, Is.Zero); continue; }
                Assert.That(seen.Contains(node.ParentKey), Is.True, node.Key + " must follow its parent " + node.ParentKey);
            }
            foreach (HairGroomNodeKind kind in Enum.GetValues(typeof(HairGroomNodeKind)))
                Assert.That(nodes.Any(node => node.Kind == kind), Is.True, "Fixture should exercise " + kind);
            Undo.ClearUndo(groom);
        }

        [Test]
        public void OutlinerStructureSignatureIgnoresPaintButTracksRowsNamesAndState()
        {
            HairGroup group = groom.Groups[0];
            HairSculptLayer layer = HairGroomCommands.AddSculptLayer(groom, group);
            int signature = HairGroomNodes.StructureSignature(HairGroomNodes.Build(groom));
            var map = group.FindMap(HairMapKind.GrowthArea);
            if (map.values.Length > 0) map.values[0] = map.values[0] > 0.5f ? 0f : 1f;
            Assert.That(HairGroomNodes.StructureSignature(HairGroomNodes.Build(groom)), Is.EqualTo(signature), "Painting must not rebuild the outliner.");
            layer.name = "Renamed";
            int renamed = HairGroomNodes.StructureSignature(HairGroomNodes.Build(groom));
            Assert.That(renamed, Is.Not.EqualTo(signature));
            layer.visible = false;
            Assert.That(HairGroomNodes.StructureSignature(HairGroomNodes.Build(groom)), Is.Not.EqualTo(renamed));
            Undo.ClearUndo(groom);
        }

        [Test]
        public void OutlinerLockColumnLocksOnlyGroupsPassesAndHelpersWithUndo()
        {
            HairGroup group = groom.Groups[0];
            HairSculptLayer layer = HairGroomCommands.AddSculptLayer(groom, group);
            HairHelper helper = HairGroomCommands.AddHelper(groom, HairHelperType.Sphere, Vector3.zero);
            HairCardStage stage = CreateEditingStage();
            try
            {
                var pass = stage.FindNode(HairGroomNodes.Key(HairGroomNodeKind.Layer, layer.Id));
                Undo.IncrementCurrentGroup();
                Assert.That(HairGroomNodes.SetLocked(stage, pass, true), Is.True);
                Assert.That(layer.locked, Is.True);
                Assert.That(stage.FindNode(pass.Key).Locked, Is.True);
                Undo.PerformUndo();
                Assert.That(layer.locked, Is.False, "Locking is undoable.");
                var helperNode = stage.FindNode(HairGroomNodes.Key(HairGroomNodeKind.Helper, helper.Id));
                Assert.That(HairGroomNodes.SetLocked(stage, helperNode, true), Is.True);
                Assert.That(helper.locked, Is.True);
                var guides = stage.FindNode(HairGroomNodes.Key(HairGroomNodeKind.Guides, group.Id));
                Assert.That(HairGroomNodes.SetLocked(stage, guides, true), Is.False, "Only groups, passes and helpers own a lock.");
                var groupNode = stage.FindNode(HairGroomNodes.Key(HairGroomNodeKind.Group, group.Id));
                Assert.That(HairGroomNodes.SetLocked(stage, groupNode, true), Is.True);
                pass = stage.FindNode(pass.Key);
                Assert.That(HairGroomNodeHandler.For(pass.Kind).CanLock(pass), Is.False, "A locked group's passes cannot be unlocked individually.");
            }
            finally { Undo.ClearUndo(groom); DestroyEditingStage(stage); }
        }

        // Editor tests run without a player loop guarantee; wait on real time, bounded by frames.
        private sealed class WaitForSecondsRealtimeOrFrames : CustomYieldInstruction
        {
            private readonly double until; private int frames;
            internal WaitForSecondsRealtimeOrFrames(float seconds) { until = EditorApplication.timeSinceStartup + seconds; }
            public override bool keepWaiting => EditorApplication.timeSinceStartup < until && ++frames < 120;
        }

        private void BuildEveryNodeKind()
        {
            HairGroup group = groom.Groups[0];
            HairSculptLayer layer = HairGroomCommands.AddSculptLayer(groom, group);
            HairGroomCommands.AddModifier(groom, group, HairModifierType.Smooth, layer);
            HairGroomCommands.AddSculptLayer(groom, group, "Finishing", true);
            HairHelper helper = HairGroomCommands.AddHelper(groom, HairHelperType.CurveRail, Vector3.zero);
            HairGroomCommands.AddConstraint(groom, group, HairConstraintType.FollowCurve, helper);
            var legacy = new HairModifierSettings { type = HairModifierType.Length };
            legacy.EnsureIntegrity(); group.modifiers.Add(legacy);
            HairGroomCommands.EnsureMap(groom, group, HairMapKind.Density);
            var population = HairGenerationEditor.AddPopulation(groom, group);
            HairGenerationEditor.AddModifier(groom, group, population, HairModifierType.Noise);
        }

        private static string StructureListing(IEnumerable<HairGroomNode> nodes)
        {
            var text = new System.Text.StringBuilder();
            foreach (var node in nodes)
                text.Append(node.Kind).Append('|').Append(node.Key).Append('|').Append(node.ParentKey).Append('|')
                    .Append(node.Step).Append('|').Append(node.Depth).Append('\n');
            return text.ToString();
        }

        private static ulong Fingerprint(string text)
        {
            ulong hash = 14695981039346656037UL;
            foreach (char c in text) unchecked { hash = (hash ^ c) * 1099511628211UL; }
            return hash;
        }
    }
}
#endif
