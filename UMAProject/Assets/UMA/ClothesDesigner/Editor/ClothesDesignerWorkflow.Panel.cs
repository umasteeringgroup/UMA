using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor
{
    /// <summary>
    /// What the designer's Scene view panel shows of the stage itself: which parts of the body and the cloth are
    /// drawn, where the view looks, and the Vertex Editor's view options.
    /// </summary>
    /// <remarks>
    /// The designer changes no slot, so it leaves out the Vertex Editor's Slots panel (its Edit column has no
    /// meaning here) and gives its own ticks instead. They hide for the eye only
    /// (<see cref="VertexEditorStage.SetSlotDisplayed"/>): a slot hidden in the Slots panel is taken off the
    /// character, and with it out of the body the cloth collides with and the sizes are measured on.
    /// </remarks>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public sealed partial class ClothesDesignerWorkflow
    {
        /// <summary>The designer has its own Show ticks, which hide for display only.</summary>
        public override bool HidesSlotsPanel => true;

        /// <summary>The Vertex Editor's view options are in the designer's closed View section.</summary>
        public override bool DrawsViewOptions => true;

        /// <summary>Slots shown and hidden together: the tiles of one body are one row.</summary>
        public sealed class ShowGroup
        {
            public string label;
            public readonly List<string> slotNames = new List<string>();
        }

        private static readonly Regex tileSuffix = new Regex(@"_UDIM\d+", RegexOptions.Compiled);
        private readonly List<ShowGroup> showGroups = new List<ShowGroup>();
        private SlotData[] showGroupsSource;
        private int showGroupsCount = -1;

        /// <summary>
        /// The rows of the Show ticks for a character's slots: slots that differ only in their UDIM tile or in the
        /// race they were baked for are one row, named without the prefix every slot shares ("UMA30_").
        /// </summary>
        public static List<ShowGroup> BuildShowGroups(IList<SlotData> slots)
        {
            var groups = new List<ShowGroup>();
            var keys = new List<string>();
            if (slots == null) return groups;
            foreach (SlotData slot in slots)
            {
                if (slot == null || slot.asset == null || slot.asset.isUtilitySlot || string.IsNullOrEmpty(slot.slotName)) continue;
                if (UMAMeshData.IsNullOrEmptyMeshData(slot.asset.meshData)) continue;
                string key = slot.slotName;
                int baked = key.IndexOf("_baked_", System.StringComparison.Ordinal);
                if (baked > 0) key = key.Substring(0, baked);
                key = tileSuffix.Replace(key, string.Empty);
                int at = keys.IndexOf(key);
                if (at < 0)
                {
                    keys.Add(key);
                    groups.Add(new ShowGroup());
                    at = groups.Count - 1;
                }
                if (!groups[at].slotNames.Contains(slot.slotName)) groups[at].slotNames.Add(slot.slotName);
            }
            // "UMA30_Body", "UMA30_Eyes": the prefix all of them share says nothing.
            string prefix = null;
            if (keys.Count > 1)
            {
                int cut = keys[0].IndexOf('_');
                prefix = cut > 0 ? keys[0].Substring(0, cut + 1) : null;
                for (int i = 1; i < keys.Count && prefix != null; i++)
                {
                    if (!keys[i].StartsWith(prefix, System.StringComparison.Ordinal) || keys[i].Length == prefix.Length) prefix = null;
                }
                if (prefix != null && keys[0].Length == prefix.Length) prefix = null;
            }
            for (int i = 0; i < groups.Count; i++)
            {
                string name = prefix != null ? keys[i].Substring(prefix.Length) : keys[i];
                groups[i].label = ObjectNames.NicifyVariableName(name.Replace('_', ' ')).Trim();
                if (groups[i].label.Length == 0) groups[i].label = keys[i];
            }
            return groups;
        }

        private List<ShowGroup> ShowGroupsFor(VertexEditorStage stage)
        {
            SlotData[] slots = stage.Character != null && stage.Character.umaData != null && stage.Character.umaData.umaRecipe != null
                ? stage.Character.umaData.umaRecipe.slotDataList
                : null;
            int count = slots != null ? slots.Length : 0;
            if (!ReferenceEquals(slots, showGroupsSource) || count != showGroupsCount)
            {
                showGroups.Clear();
                showGroups.AddRange(BuildShowGroups(slots));
                showGroupsSource = slots;
                showGroupsCount = count;
            }
            return showGroups;
        }

        private static bool GroupShown(VertexEditorStage stage, ShowGroup group)
        {
            foreach (string slotName in group.slotNames) if (stage.IsSlotDisplayed(slotName)) return true;
            return false;
        }

        private static readonly string[] frameNames = { "All", "Head", "Torso", "Arms", "Legs" };
        private static readonly string[] frameTips =
        {
            "Look at the whole body and the cloth.",
            "Look at the head and neck.",
            "Look at the torso, from the neck to the crotch.",
            "Look at both arms and the hands.",
            "Look at the legs and feet."
        };

        /// <summary>
        /// One line: the Show fold and the Frame buttons. Opened, a tick for each part of the body and for the cloth.
        /// </summary>
        private void DrawShowSection(VertexEditorStage stage, DesignerSession session)
        {
            List<ShowGroup> groups = ShowGroupsFor(stage);
            int hidden = session.ClothShown ? 0 : 1;
            foreach (ShowGroup group in groups) if (!GroupShown(stage, group)) hidden++;

            const string prefKey = "UMA.ClothesDesigner.Section.Show";
            bool open = SessionState.GetBool(prefKey, false);
            var title = new GUIContent(hidden == 0 ? "Show" : "Show (" + hidden + " hidden)",
                "Which parts of the body, and the cloth, are drawn in the Scene view. A hidden part is only not drawn: the cloth still lies on it and the sizes are still measured on it.");
            float titleWidth = EditorStyles.foldoutHeader.CalcSize(title).x + 6f;
            GUIStyle mini = EditorStyles.miniButton;
            float frameWidth = EditorStyles.miniLabel.CalcSize(new GUIContent("Frame")).x + 8f;
            foreach (string name in frameNames) frameWidth += mini.CalcSize(new GUIContent(name)).x + 2f;
            bool frameOnTitleRow = titleWidth + frameWidth <= panelWidth;

            EditorGUILayout.BeginHorizontal();
            Rect titleRect = GUILayoutUtility.GetRect(titleWidth, EditorGUIUtility.singleLineHeight + 2f, EditorStyles.foldoutHeader, GUILayout.Width(titleWidth));
            bool now = EditorGUI.Foldout(titleRect, open, title, true, EditorStyles.foldoutHeader);
            if (now != open) SessionState.SetBool(prefKey, now);
            GUILayout.FlexibleSpace();
            if (frameOnTitleRow) DrawFrameButtons(stage, session);
            EditorGUILayout.EndHorizontal();
            if (!frameOnTitleRow)
            {
                EditorGUILayout.BeginHorizontal();
                DrawFrameButtons(stage, session);
                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();
            }
            if (!now) return;

            // The ticks, as many a row as fit the panel.
            ShowGroup toggled = null;
            bool toggleCloth = false;
            float used = 0f;
            EditorGUILayout.BeginHorizontal();
            for (int row = -1; row < groups.Count; row++)
            {
                // The cloth first: it is what the designer is about.
                bool cloth = row < 0;
                int i = Mathf.Max(0, row);
                var content = cloth
                    ? new GUIContent("Cloth", "Draw the cloth. Hidden, it is still there: it simulates, and the tools still work on it.")
                    : new GUIContent(groups[i].label, groups[i].slotNames.Count > 1 ? groups[i].slotNames.Count + " slots: " + string.Join(", ", groups[i].slotNames) : groups[i].slotNames[0]);
                float width = EditorStyles.toggle.CalcSize(content).x + 12f;
                if (used > 0f && used + width > panelWidth)
                {
                    GUILayout.FlexibleSpace();
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.BeginHorizontal();
                    used = 0f;
                }
                bool shown = cloth ? session.ClothShown : GroupShown(stage, groups[i]);
                if (GUILayout.Toggle(shown, content, GUILayout.Width(width)) != shown)
                {
                    if (cloth) toggleCloth = true;
                    else toggled = groups[i];
                }
                used += width;
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            if (toggleCloth)
            {
                session.ClothShown = !session.ClothShown;
                SceneView.RepaintAll();
            }
            if (toggled != null)
            {
                bool show = !GroupShown(stage, toggled);
                foreach (string slotName in toggled.slotNames) stage.SetSlotDisplayed(slotName, show);
                if (!show && GroupShown(stage, toggled)) Debug.LogWarning("[Clothes Designer] '" + toggled.label + "' could not be hidden.");
            }
        }

        private void DrawFrameButtons(VertexEditorStage stage, DesignerSession session)
        {
            BodyLandmarks marks = session.Body != null ? session.Body.Landmarks : null;
            GUILayout.Label(new GUIContent("Frame", "Point the Scene view at a part of the body."), EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
            for (int i = 0; i < frameNames.Length; i++)
            {
                GUIStyle style = i == 0 ? EditorStyles.miniButtonLeft : i == frameNames.Length - 1 ? EditorStyles.miniButtonRight : EditorStyles.miniButtonMid;
                // The parts need the skeleton's joints; the whole body does not.
                using (new EditorGUI.DisabledScope(i > 0 && (marks == null || !marks.valid || !marks.limbs)))
                {
                    if (!GUILayout.Button(new GUIContent(frameNames[i], frameTips[i]), style, GUILayout.ExpandWidth(false))) continue;
                }
                if (i == 0) session.FrameFittingBody();
                else if (TryBodyPartBounds(session.Body.Bounds, marks, i, out Bounds part)) FrameInRendererSpace(stage, part);
            }
        }

        /// <summary>
        /// The box round a part of the body, in the renderer's space: 1 head, 2 torso, 3 arms, 4 legs
        /// (the order of the Frame buttons). False without the skeleton's joints.
        /// </summary>
        public static bool TryBodyPartBounds(Bounds body, BodyLandmarks m, int part, out Bounds bounds)
        {
            bounds = body;
            if (m == null || !m.valid || !m.limbs) return false;
            Vector3 min, max;
            switch (part)
            {
                case 1:
                    min = new Vector3(m.headCenter.x - m.headHalf.x, m.neckY, m.headCenter.y - m.headHalf.y);
                    max = new Vector3(m.headCenter.x + m.headHalf.x, m.headTopY, m.headCenter.y + m.headHalf.y);
                    break;
                case 2:
                    min = new Vector3(Mathf.Min(m.leftShoulder.x, m.rightShoulder.x) - m.armRadius, m.crotchY - 0.03f, body.min.z);
                    max = new Vector3(Mathf.Max(m.leftShoulder.x, m.rightShoulder.x) + m.armRadius, m.neckY + 0.02f, body.max.z);
                    break;
                case 3:
                {
                    // The hands reach on past the wrists.
                    Vector3 leftHand = m.leftWrist + (m.leftWrist - m.leftShoulder).normalized * 0.2f;
                    Vector3 rightHand = m.rightWrist + (m.rightWrist - m.rightShoulder).normalized * 0.2f;
                    var arms = new Bounds(m.leftShoulder, Vector3.zero);
                    arms.Encapsulate(m.rightShoulder);
                    arms.Encapsulate(leftHand);
                    arms.Encapsulate(rightHand);
                    arms.Expand(Mathf.Max(0.02f, m.armRadius) * 2f);
                    bounds = arms;
                    return true;
                }
                case 4:
                    min = new Vector3(Mathf.Min(Mathf.Min(m.leftHip.x, m.rightHip.x), Mathf.Min(m.leftAnkle.x, m.rightAnkle.x)) - m.legRadius, body.min.y, body.min.z);
                    max = new Vector3(Mathf.Max(Mathf.Max(m.leftHip.x, m.rightHip.x), Mathf.Max(m.leftAnkle.x, m.rightAnkle.x)) + m.legRadius, Mathf.Max(m.crotchY, Mathf.Max(m.leftHip.y, m.rightHip.y)), body.max.z);
                    break;
                default:
                    return false;
            }
            bounds = new Bounds((min + max) * 0.5f, max - min);
            return true;
        }

        private static void FrameInRendererSpace(VertexEditorStage stage, Bounds local)
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) return;
            Renderer renderer = stage.CharacterRenderer;
            Bounds world = local;
            if (renderer != null)
            {
                Transform t = renderer.transform;
                world = new Bounds(t.TransformPoint(local.center), Vector3.zero);
                for (int corner = 0; corner < 8; corner++)
                {
                    var offset = new Vector3((corner & 1) == 0 ? -local.extents.x : local.extents.x, (corner & 2) == 0 ? -local.extents.y : local.extents.y, (corner & 4) == 0 ? -local.extents.z : local.extents.z);
                    world.Encapsulate(t.TransformPoint(local.center + offset));
                }
            }
            view.Frame(world, false);
            view.Repaint();
        }

        /// <summary>The Vertex Editor's own view options (materials, vertex colours, wireframe, lighting), folded away.</summary>
        private void DrawViewSection(VertexEditorStage stage)
        {
            if (!Section("View", "View", false)) return;
            stage.DrawViewOptions();
        }

        /// <summary>A fold inside a section: a plain foldout, where a section has the header look.</summary>
        private static bool SubSection(string key, string title, bool defaultOpen = false)
        {
            string prefKey = "UMA.ClothesDesigner.Section." + key;
            bool open = SessionState.GetBool(prefKey, defaultOpen);
            bool now = EditorGUILayout.Foldout(open, title, true);
            if (now != open) SessionState.SetBool(prefKey, now);
            return now;
        }

        /// <summary>Save, and a small menu beside it with Save As, for the row of a pattern or a fit.</summary>
        private static void DrawSaveButtons(bool enabled, string what, string saveTip, string saveAsTip, System.Func<bool, bool> save)
        {
            using (new EditorGUI.DisabledScope(!enabled))
            {
                if (GUILayout.Button(new GUIContent("Save", saveTip), EditorStyles.miniButtonLeft, GUILayout.Width(40f))) save(false);
                if (EditorGUILayout.DropdownButton(new GUIContent(string.Empty, saveAsTip), FocusType.Passive, EditorStyles.miniPullDown, GUILayout.Width(18f)))
                {
                    var menu = new GenericMenu();
                    menu.AddItem(new GUIContent("Save " + what + " As..."), false, () => save(true));
                    menu.ShowAsContext();
                }
            }
        }
    }
}
