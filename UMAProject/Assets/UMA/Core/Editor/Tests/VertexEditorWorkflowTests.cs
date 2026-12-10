#if UNITY_EDITOR
using System;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// The registry of workflows that plugins add to the Vertex Editor: what can be registered, the
    /// order of the buttons, and that a reload cannot leave two of one workflow.
    /// </summary>
    public sealed class VertexEditorWorkflowTests
    {
        private sealed class TestWorkflow : VertexEditorWorkflow
        {
            private readonly string id;
            private readonly int order;
            private readonly GUIContent content;

            public TestWorkflow(string id, int order = 100, string label = "Test")
            {
                this.id = id;
                this.order = order;
                content = new GUIContent(label);
            }

            public override string Id => id;
            public override GUIContent ToolbarContent => content;
            public override int Order => order;
        }

        private sealed class BarHidingWorkflow : VertexEditorWorkflow
        {
            private readonly bool fails;

            public BarHidingWorkflow(bool fails)
            {
                this.fails = fails;
            }

            public override string Id => IdB;
            public override GUIContent ToolbarContent { get; } = new GUIContent("Hides Bars");
            public override bool HidesWorkflowBars => fails ? throw new InvalidOperationException("bar check failed") : true;
            public override bool HidesSlotsPanel => fails ? throw new InvalidOperationException("slots check failed") : true;
            public override bool DrawsViewOptions => fails ? throw new InvalidOperationException("view check failed") : true;
        }

        private const string IdA = "uma.tests.workflow-a";
        private const string IdB = "uma.tests.workflow-b";

        [TearDown]
        public void Remove()
        {
            VertexEditorWorkflows.Unregister(IdA);
            VertexEditorWorkflows.Unregister(IdB);
        }

        [Test]
        public void Register_AgainWithTheSameId_ReplacesTheEarlierOne()
        {
            var first = new TestWorkflow(IdA);
            var second = new TestWorkflow(IdA);
            VertexEditorWorkflows.Register(first);
            VertexEditorWorkflows.Register(second);
            Assert.That(VertexEditorWorkflows.Find(IdA), Is.SameAs(second));
            Assert.That(VertexEditorWorkflows.All, Has.No.Member(first));
        }

        [TestCase("Sculpt")]
        public void Register_RefusesAnIdThatIsEmptyOrBuiltIn(string id)
        {
            // The refusal is reported as a warning, which does not fail a test.
            Assert.That(VertexEditorWorkflows.Register(new TestWorkflow(id)), Is.False);
            Assert.That(VertexEditorWorkflows.Find(id), Is.Null);
        }

        [Test]
        public void All_IsOrderedByOrderThenId()
        {
            var late = new TestWorkflow(IdA, 900000);
            var later = new TestWorkflow(IdB, 900001);
            VertexEditorWorkflows.Register(later);
            VertexEditorWorkflows.Register(late);
            int lateIndex = IndexOf(late), laterIndex = IndexOf(later);
            Assert.That(lateIndex, Is.GreaterThanOrEqualTo(0));
            Assert.That(laterIndex, Is.GreaterThan(lateIndex));
        }

        [Test]
        public void WorkflowBars_AreShownUnlessTheActiveWorkflowHidesThem()
        {
            Assert.That(new TestWorkflow(IdA).HidesWorkflowBars, Is.False, "a workflow keeps the bars unless it asks");
            Assert.That(VertexEditorWorkflows.HidesBars(new TestWorkflow(IdA)), Is.False);
            Assert.That(VertexEditorWorkflows.HidesBars(null), Is.False, "no plugin workflow is active");
            Assert.That(VertexEditorWorkflows.HidesBars(new BarHidingWorkflow(false)), Is.True);
        }

        [Test]
        public void SlotsPanelAndViewOptions_AreTheStagesUnlessTheWorkflowTakesThem()
        {
            Assert.That(new TestWorkflow(IdA).HidesSlotsPanel, Is.False, "a workflow keeps the Slots panel unless it asks");
            Assert.That(new TestWorkflow(IdA).DrawsViewOptions, Is.False, "the stage draws the view options unless the workflow asks");
            Assert.That(VertexEditorWorkflows.HidesSlots(null), Is.False);
            Assert.That(VertexEditorWorkflows.DrawsViewOptions(null), Is.False);
            Assert.That(VertexEditorWorkflows.HidesSlots(new TestWorkflow(IdA)), Is.False);
            Assert.That(VertexEditorWorkflows.DrawsViewOptions(new TestWorkflow(IdA)), Is.False);
            Assert.That(VertexEditorWorkflows.HidesSlots(new BarHidingWorkflow(false)), Is.True);
            Assert.That(VertexEditorWorkflows.DrawsViewOptions(new BarHidingWorkflow(false)), Is.True);
        }

        [Test]
        public void SlotsPanelAndViewOptions_StayTheStages_WhenTheWorkflowFailsToSay()
        {
            UnityEngine.TestTools.LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("slots check failed"));
            Assert.That(VertexEditorWorkflows.HidesSlots(new BarHidingWorkflow(true)), Is.False);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("view check failed"));
            Assert.That(VertexEditorWorkflows.DrawsViewOptions(new BarHidingWorkflow(true)), Is.False);
        }

        [Test]
        public void WorkflowBars_AreShown_WhenTheWorkflowFailsToSay()
        {
            // A failing plugin must not take the way back to the built-in workflows with it.
            LogAssert.Expect(LogType.Exception, new Regex("bar check failed"));
            Assert.That(VertexEditorWorkflows.HidesBars(new BarHidingWorkflow(true)), Is.False);
        }

        private static int IndexOf(VertexEditorWorkflow workflow)
        {
            for (int i = 0; i < VertexEditorWorkflows.All.Count; i++)
            {
                if (VertexEditorWorkflows.All[i] == workflow)
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
#endif
