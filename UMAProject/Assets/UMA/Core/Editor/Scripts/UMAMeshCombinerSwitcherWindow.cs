using UnityEngine;
using UnityEditor;

namespace UMA.Editors
{
    public class UMAMeshCombinerSwitcherWindow : EditorWindow
    {
        private enum CombinerMode
        {
            Jobified,
            Incremental,
            DefaultBoneBaking,
            BoneBakingCompatibility,
            Default
        }

        private UMAGenerator _generator;
        private UMAGeneratorOverride _generatorParms;
        private CombinerMode _selected;
        private bool _switchRequested;
        private Vector2 _scrollPos;

        [MenuItem("UMA/Tools/Mesh Tools/Mesh Combiner Switcher", priority = 111)]
        public static void ShowWindow()
        {
            var window = GetWindow<UMAMeshCombinerSwitcherWindow>();
            window.titleContent = new GUIContent("Combiner", EditorGUIUtility.IconContent("Settings").image);
            window.minSize = new Vector2(180f, 100f);
            window.Show();
        }

        private void OnEnable()
        {
            RefreshGenerator();
        }

        private void OnFocus()
        {
            RefreshGenerator();
        }

        private void RefreshGenerator()
        {
            _generator = UMAToolbarActions.GetGenerator();
            _generatorParms = _generator == null
                ? UMAToolbarActions.GetGeneratorParms()
                : null;
            _otherGenerators = DescribeOtherGenerators(_generator);
        }

        // Empty when the generator shown is the only one loaded.
        private string _otherGenerators = string.Empty;

        private static string DescribeOtherGenerators(UMAGenerator used)
        {
            if (used == null)
            {
                return string.Empty;
            }

            var others = UMAToolbarActions.GetUnusedGenerators(used);
            if (others.Count == 0)
            {
                return string.Empty;
            }

            var text = new System.Text.StringBuilder();
            text.Append("More than one UMAGenerator is loaded. Characters are built with '")
                .Append(used.name)
                .Append("', which is the one shown and switched here. Not used:");
            for (int i = 0; i < others.Count; i++)
            {
                UMAGenerator other = others[i];
                text.Append("\n  '").Append(other.name).Append("' (")
                    .Append(UMAToolbarActions.GetCurrentCombinerNameForTargets(other, null))
                    .Append(" combiner");
                if (!other.gameObject.activeInHierarchy) text.Append(", inactive");
                if (other.gameObject.scene != used.gameObject.scene) text.Append(", scene '").Append(other.gameObject.scene.name).Append("'");
                text.Append(")");
            }
            text.Append("\nRemove the extra generators so there is no doubt which one builds.");
            return text.ToString();
        }

        private void OnGUI()
        {
            // The first build after this window opened can settle on a generator; follow it.
            if (Event.current.type == EventType.Layout)
            {
                UMAGenerator used = UMAToolbarActions.GetGenerator();
                if (used != _generator)
                {
                    RefreshGenerator();
                }
            }

            if (_generator == null && _generatorParms == null)
            {
                RefreshGenerator();
                if (_generator == null && _generatorParms == null)
                {
                    EditorGUILayout.HelpBox(
                        "No scene UMAGenerator or GeneratorParms object was found.",
                        MessageType.Warning);
                    return;
                }
            }

            EditorGUILayout.Space(4f);

            EditorGUILayout.HelpBox(
                "Switching mesh combiners requires a full character rebuild to take effect. " +
                "Existing generated characters will not reflect the change until they are rebuilt.",
                MessageType.Warning);

            if (!string.IsNullOrEmpty(_otherGenerators))
            {
                EditorGUILayout.HelpBox(_otherGenerators, MessageType.Warning);
            }

            EditorGUILayout.Space(6f);

            // ── Current combiner indicator ──────────────────────
            EditorGUILayout.LabelField(
                _generator != null ? "Generator:" : "Generator Parameters:",
                _generator != null ? _generator.name : _generatorParms.name,
                EditorStyles.miniLabel);
            var current = GetCurrentCombiner();
            EditorGUILayout.LabelField("Current:", current, EditorStyles.boldLabel);

            EditorGUILayout.Space(6f);

            // ── Combiner selection toggle group ─────────────────
            EditorGUILayout.LabelField("Switch To:", EditorStyles.miniLabel);
            _switchRequested = false;

            _scrollPos = EditorGUILayout.BeginScrollView(_scrollPos, GUILayout.ExpandHeight(true));

            DrawCombinerToggle("Jobified", CombinerMode.Jobified,
                "Fast, job-based parallel mesh combining. Good for most use cases.",
                current);

            DrawCombinerToggle("Incremental", CombinerMode.Incremental,
                "Amortizes mesh generation and blendshape loading over multiple frames using the generator's Max Multi-Step Work budget.",
                current);

            DrawCombinerToggle("Default Bone Baking", CombinerMode.DefaultBoneBaking,
                "Recommended bone-baking combiner. Reuses the Default combiner's renderer, material, and multi-renderer pipeline while baking unused bones.",
                current);

            DrawCombinerToggle("Bone Baking (Compatibility)", CombinerMode.BoneBakingCompatibility,
                "Compatibility component for existing scenes that reference UMABoneBakingMeshCombiner. It uses the same default-derived baking implementation.",
                current);

            DrawCombinerToggle("Default", CombinerMode.Default,
                "Single-threaded, straightforward mesh combining. Reliable fallback.",
                current);

            EditorGUILayout.EndScrollView();

            if (_switchRequested)
            {
                _switchRequested = false;
                ApplyCombiner(_selected);
            }
        }

        private void DrawCombinerToggle(string label, CombinerMode mode, string tooltip, string currentName)
        {
            bool isCurrent = currentName.EndsWith(label + " Combiner");
            GUI.enabled = !isCurrent;
            // A button, so only a click switches. This was a toggle drawn "on" for the remembered
            // selection, which starts as Jobified: a toggle reports its value on every repaint, so
            // just opening the window switched a generator on any other combiner to Jobified.
            if (GUILayout.Button(new GUIContent(label + " Combiner", tooltip), EditorStyles.miniButton))
            {
                _selected = mode;
                _switchRequested = true;
            }
            GUI.enabled = true;
        }

        private string GetCurrentCombiner()
        {
            UMAMeshCombiner combiner = _generator != null
                ? _generator.meshCombiner
                : _generatorParms != null ? _generatorParms.meshCombiner : null;
            if (combiner is UMAJobifiedMeshCombiner) return "Jobified Combiner";
            if (combiner is UMAIncrementalMeshCombiner) return "Incremental Combiner";
            if (combiner != null && combiner.GetType() == typeof(UMADefaultBoneBakingMeshCombiner)) return "Default Bone Baking Combiner";
            if (combiner != null && combiner.GetType() == typeof(UMABoneBakingMeshCombiner)) return "Bone Baking (Compatibility) Combiner";
            if (combiner is UMADefaultBoneBakingMeshCombiner) return "Default Bone Baking Combiner";
            if (combiner is UMADefaultMeshCombiner) return "Default Combiner";
            return combiner == null ? "None" : combiner.GetType().Name;
        }

        private void ApplyCombiner(CombinerMode mode)
        {
            switch (mode)
            {
                case CombinerMode.Jobified:
                    UseMeshCombiner<UMAJobifiedMeshCombiner>();
                    break;
                case CombinerMode.Incremental:
                    UseMeshCombiner<UMAIncrementalMeshCombiner>();
                    break;
                case CombinerMode.DefaultBoneBaking:
                    UseMeshCombiner<UMADefaultBoneBakingMeshCombiner>();
                    break;
                case CombinerMode.BoneBakingCompatibility:
                    UseMeshCombiner<UMABoneBakingMeshCombiner>();
                    break;
                case CombinerMode.Default:
                    UseMeshCombiner<UMADefaultMeshCombiner>();
                    break;
            }
            Repaint();
        }

        private void UseMeshCombiner<T>(UMAGenerator gen = null)
            where T : UMAMeshCombiner
        {
            UMAGenerator targetGenerator = gen ?? _generator;
            UMAToolbarActions.UseMeshCombinerForTargets<T>(
                targetGenerator,
                targetGenerator == null ? _generatorParms : null);
        }
    }
}
