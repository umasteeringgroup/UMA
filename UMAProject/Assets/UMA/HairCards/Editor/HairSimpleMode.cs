using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UMA.HairCards.Editor
{
    internal sealed partial class HairEditorPreferences
    {
        private const string SimpleModeKey = "simple-mode";
        private const string SimpleValue = "simple", AdvancedValue = "advanced";

        /// <summary>Session-only value used by tests and scripts instead of the saved preference.
        /// While it is set, reads and writes of <see cref="SimpleMode"/> never touch the file.</summary>
        internal static bool? SimpleModeOverride;

        /// <summary>Raised after Simple / Advanced changes. Open hair windows and the Scene view are
        /// repainted at the same time.</summary>
        internal static event Action SimpleModeChanged;

        /// <summary>True for Simple mode (the default for a user who never chose), false for Advanced.
        /// Stored per user in UserSettings with the other hair editor preferences.</summary>
        internal static bool SimpleMode
        {
            get => SimpleModeOverride ?? ResolveSimpleMode(instance.Get(SimpleModeKey));
            set
            {
                if (value == SimpleMode) return;
                if (SimpleModeOverride.HasValue) SimpleModeOverride = value;
                else
                {
                    if (Suspended) return;
                    instance.Put(SimpleModeKey, value ? SimpleValue : AdvancedValue);
                    instance.Save(true);
                }
                NotifySimpleModeChanged();
            }
        }

        /// <summary>Saved text to mode. Nothing saved (or anything unknown) means Simple.</summary>
        internal static bool ResolveSimpleMode(string stored) => stored != AdvancedValue;

        /// <summary>The saved entry and its position, so a test can put it back exactly.</summary>
        internal static KeyValuePair<int, string> CaptureSimpleModeEntry()
        {
            List<Entry> list = instance.entries;
            int index = list.FindIndex(entry => entry.key == SimpleModeKey);
            return new KeyValuePair<int, string>(index, index >= 0 ? list[index].json : null);
        }

        /// <summary>Test hook: forget the saved choice in memory only (nothing is written).</summary>
        internal static void ForgetSimpleModeInMemory() => instance.entries.RemoveAll(entry => entry.key == SimpleModeKey);

        /// <summary>Test hook: restore a captured entry in memory, at its old position (nothing is written).</summary>
        internal static void RestoreSimpleModeEntryInMemory(KeyValuePair<int, string> saved)
        {
            List<Entry> list = instance.entries;
            list.RemoveAll(entry => entry.key == SimpleModeKey);
            if (saved.Value == null) return;
            list.Insert(Mathf.Clamp(saved.Key, 0, list.Count), new Entry { key = SimpleModeKey, json = saved.Value });
        }

        private static void NotifySimpleModeChanged()
        {
            SimpleModeChanged?.Invoke();
            HairGroomWorkspace.RepaintOpenWindows();
            SceneView.RepaintAll();
        }
    }

    /// <summary>
    /// The one place that decides what Simple mode hides. Draw sites ask with a single check;
    /// change the lists below to change what a first-time user sees. Items already in the groom
    /// (modifiers, constraints, helpers) and the active tool are never hidden; Simple mode only
    /// removes the ability to add hidden types, the hidden tool buttons, and rarely used settings.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    internal static class HairSimpleMode
    {
        internal static bool Enabled => HairEditorPreferences.SimpleMode;

        internal const string HintText = "More in Advanced mode";
        private const string HintTooltip = "Simple mode hides less common tools and settings. Switch with Simple | Advanced on the Scene toolbar or in Hair Preview & Settings → Settings.";

        // ---- Scene tools -------------------------------------------------------------------

        /// <summary>Tools shown in Simple mode: paint growth, then comb and trim the guides.</summary>
        private static readonly HashSet<HairSceneTool> SimpleTools = new HashSet<HairSceneTool>
        {
            HairSceneTool.Select, HairSceneTool.PaintGrowth, HairSceneTool.Comb, HairSceneTool.Grab,
            HairSceneTool.Smooth, HairSceneTool.Length, HairSceneTool.Cut, HairSceneTool.Erase,
            HairSceneTool.EditCards // fixing one bad card is a basic need
        };

        /// <summary>Whether a tool button is shown. The active tool always is, so it can be switched off.</summary>
        internal static bool IsToolVisible(HairSceneTool tool, HairSceneTool? activeTool = null) =>
            !Enabled || SimpleTools.Contains(tool) || (activeTool.HasValue && activeTool.Value == tool);

        internal static bool IsToolVisible(HairSceneTool tool, HairCardStage stage) =>
            IsToolVisible(tool, stage != null ? stage.SceneTool : (HairSceneTool?)null);

        /// <summary>Keyboard shortcuts for hidden tools do nothing in Simple mode.</summary>
        internal static bool IsShortcutAllowed(HairSceneTool tool) => IsToolVisible(tool, HairCardStage.ActiveStage);

        internal static int VisibleToolCount(IEnumerable<HairSceneTool> tools, HairSceneTool? activeTool)
        {
            int count = 0;
            foreach (HairSceneTool tool in tools) if (IsToolVisible(tool, activeTool)) count++;
            return count;
        }

        internal static int VisibleGroupCount(HairSceneTool[][] groups, HairSceneTool? activeTool)
        {
            int count = 0;
            foreach (HairSceneTool[] group in groups) if (VisibleToolCount(group, activeTool) > 0) count++;
            return count;
        }

        /// <summary>The floating tool toolbar's extra "more tools" button.</summary>
        internal static int ToolbarHintButtons => Enabled ? 1 : 0;

        /// <summary>A small button at the end of the floating tools: tells that more tools exist and switches to Advanced.</summary>
        internal static void DrawToolbarHint(StageFloatingToolbar toolbar, ref float y)
        {
            if (!Enabled || toolbar == null) return;
            if (toolbar.Button(ref y, (Texture2D)null, "…", "More tools in Advanced mode. Click to switch to Advanced."))
                HairEditorPreferences.SimpleMode = false;
        }

        // ---- Modifiers ---------------------------------------------------------------------

        /// <summary>Modifier types offered by "Add modifier" menus in Simple mode.</summary>
        private static readonly HashSet<HairModifierType> SimpleModifiers = new HashSet<HairModifierType>
        {
            HairModifierType.Length, HairModifierType.Gravity, HairModifierType.Wave, HairModifierType.Curl,
            HairModifierType.Noise, HairModifierType.Clump, HairModifierType.Smooth, HairModifierType.Lift,
            HairModifierType.Ringlets
        };

        /// <summary>Whether "Add modifier" offers this type. Existing modifiers of any type are always shown and editable.</summary>
        internal static bool IsModifierOffered(HairModifierType type) => !Enabled || SimpleModifiers.Contains(type);

        /// <summary>Adds a disabled "More in Advanced mode" item after a filtered menu list.</summary>
        internal static void AddMenuHint(GenericMenu menu, string prefix, bool separator = true)
        {
            if (!Enabled || menu == null) return;
            if (separator) menu.AddSeparator(prefix ?? string.Empty);
            menu.AddDisabledItem(new GUIContent((prefix ?? string.Empty) + HintText));
        }

        // ---- Settings sections --------------------------------------------------------------

        internal const string GrowthStorage = "growth.storage";
        internal const string GrowthClipboard = "growth.clipboard";
        internal const string GrowthVertexSelection = "growth.vertex-selection";
        internal const string GuidesManualTools = "guides.manual-tools";
        internal const string GuidesGenerationTuning = "guides.generation-tuning";
        internal const string GroomRepairStretch = "groom.repair-stretch";
        internal const string GroomGravityTuning = "groom.gravity-tuning";
        internal const string CardsMakeUnique = "cards.make-unique";
        internal const string CardsSurfaceClearance = "cards.surface-clearance";
        internal const string CardsSampling = "cards.sampling";
        internal const string CardsVertexColors = "cards.vertex-colors";
        internal const string AtlasSecondPass = "atlas.second-pass";
        internal const string AtlasExtraMaps = "atlas.extra-maps";
        internal const string PopulationRootPlacement = "population.root-placement";
        internal const string PopulationShapeResolution = "population.shape-resolution";
        internal const string RingletCurveConstruction = "ringlets.curve-construction";
        internal const string OptimizeLodDetails = "optimize.lod-details";
        internal const string BakeOptions = "bake.options";
        internal const string AddHelpers = "add.helpers";
        internal const string AddConstraints = "add.constraints";
        internal const string AddFormGroups = "add.form-groups";
        internal const string OutlinerEmptyConstraints = "outliner.empty-constraints";
        internal const string OutlinerEmptyHelpers = "outliner.empty-helpers";
        internal const string OutlinerScalpShading = "outliner.scalp-shading";

        /// <summary>Sections hidden in Simple mode. Remove an id to show that section in Simple mode too.</summary>
        internal static readonly HashSet<string> HiddenSections = new HashSet<string>
        {
            GrowthStorage, GrowthClipboard, GrowthVertexSelection,
            GuidesManualTools, GuidesGenerationTuning,
            GroomRepairStretch, GroomGravityTuning,
            CardsMakeUnique, CardsSurfaceClearance, CardsSampling, CardsVertexColors,
            AtlasSecondPass, AtlasExtraMaps,
            PopulationRootPlacement, PopulationShapeResolution, RingletCurveConstruction,
            OptimizeLodDetails, BakeOptions,
            AddHelpers, AddConstraints, AddFormGroups,
            OutlinerEmptyConstraints, OutlinerEmptyHelpers, OutlinerScalpShading
        };

        /// <summary>Whether a less common section is drawn. <paramref name="inUse"/> keeps it visible
        /// when it already holds a non-default value in the open groom.</summary>
        internal static bool ShowAdvancedSection(string id, bool inUse = false) =>
            !Enabled || inUse || id == null || !HiddenSections.Contains(id);

        /// <summary>A small grey line where Simple mode hid settings.</summary>
        internal static void DrawHiddenHint()
        {
            if (!Enabled) return;
            EditorGUILayout.LabelField(new GUIContent(HintText, HintTooltip), EditorStyles.centeredGreyMiniLabel);
        }

        // ---- Groom Outliner -----------------------------------------------------------------

        /// <summary>Outliner rows without empty Constraints / Shared Helpers branches (and an unused
        /// Scalp Vertex Shading item) in Simple mode. Rows with content and the selection are kept.</summary>
        internal static IReadOnlyList<HairGroomNode> FilterOutlinerNodes(IReadOnlyList<HairGroomNode> nodes, string selectedKey)
        {
            if (!Enabled || nodes == null) return nodes;
            List<HairGroomNode> kept = null;
            for (int i = 0; i < nodes.Count; i++)
            {
                HairGroomNode node = nodes[i];
                bool hide = node != null && node.Key != selectedKey && !node.HasChildren && (
                    (node.Kind == HairGroomNodeKind.Constraints && !ShowAdvancedSection(OutlinerEmptyConstraints)) ||
                    (node.Kind == HairGroomNodeKind.Helpers && !ShowAdvancedSection(OutlinerEmptyHelpers)) ||
                    (node.Kind == HairGroomNodeKind.ScalpShading && !ShowAdvancedSection(OutlinerScalpShading,
                        node.Group?.generation?.scalp?.enabled == true || node.Group?.generation?.scalp?.meshModifier != null)));
                if (hide && kept == null) { kept = new List<HairGroomNode>(nodes.Count); for (int j = 0; j < i; j++) kept.Add(nodes[j]); }
                else if (!hide) kept?.Add(node);
            }
            return kept ?? nodes;
        }

        // ---- The switch ---------------------------------------------------------------------

        /// <summary>"Simple | Advanced" for an IMGUI toolbar.</summary>
        internal static void DrawToolbarSwitch()
        {
            bool simple = Enabled;
            bool pickSimple = GUILayout.Toggle(simple, new GUIContent("Simple", "Show the common tools and settings only. Items already in the groom stay visible."),
                EditorStyles.toolbarButton, GUILayout.Width(50f));
            bool pickAdvanced = GUILayout.Toggle(!simple, new GUIContent("Advanced", "Show every tool, modifier, helper and setting."),
                EditorStyles.toolbarButton, GUILayout.Width(66f));
            if (pickSimple && !simple) HairEditorPreferences.SimpleMode = true;
            else if (pickAdvanced && simple) HairEditorPreferences.SimpleMode = false;
        }

        /// <summary>The switch with a short explanation, for the Settings page.</summary>
        internal static void DrawPreferencesRow()
        {
            EditorGUILayout.LabelField("Interface", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                bool simple = Enabled;
                if (GUILayout.Toggle(simple, "Simple", EditorStyles.miniButtonLeft, GUILayout.Width(80f)) && !simple) HairEditorPreferences.SimpleMode = true;
                if (GUILayout.Toggle(!simple, "Advanced", EditorStyles.miniButtonRight, GUILayout.Width(80f)) && simple) HairEditorPreferences.SimpleMode = false;
                GUILayout.FlexibleSpace();
            }
            EditorGUILayout.LabelField("Simple shows the common path from growth painting to baked hair. Advanced shows every tool, modifier, helper and setting. Items already in a groom are always shown.",
                EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space(6f);
        }

        /// <summary>Checked menu items for a "more" menu.</summary>
        internal static void AddModeMenuItems(GenericMenu menu)
        {
            if (menu == null) return;
            bool simple = Enabled;
            menu.AddItem(new GUIContent("Simple Mode"), simple, () => HairEditorPreferences.SimpleMode = true);
            menu.AddItem(new GUIContent("Advanced Mode"), !simple, () => HairEditorPreferences.SimpleMode = false);
        }
    }
}
