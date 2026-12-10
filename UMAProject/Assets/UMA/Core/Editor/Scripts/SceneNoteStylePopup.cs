using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UMA
{
    /// <summary>
    /// Popup that edits the style of one or more <see cref="SceneNote"/>s, or the project's default note style
    /// (<see cref="SceneNoteDefaults"/>). Note changes go through a SerializedObject, so they are saved with the scene
    /// (or as prefab overrides), support Undo and edit several notes at once; default changes are saved to
    /// ProjectSettings. Opened from the SceneNote Inspector's Edit Style button and from the UMA/Notes menu.
    /// </summary>
    public class SceneNoteStylePopup : PopupWindowContent
    {
        private const float Width = 330f;
        private const float LabelWidth = 130f;

        private readonly SceneNote[] notes;
        private readonly bool editsDefaults;
        private readonly SerializedObject serializedObject;
        private SerializedObject defaultsObject;
        private float measuredHeight;

        private static readonly string[] TextFields =
        {
            "TitleFontSize", "TitleFontStyle", "InfoFontSize", "InfoFontStyle", "Alignment"
        };

        public SceneNoteStylePopup(SceneNote[] notes)
        {
            this.notes = notes;
            serializedObject = new SerializedObject(notes);
        }

        private SceneNoteStylePopup()
        {
            editsDefaults = true;
            serializedObject = new SerializedObject(SceneNoteDefaults.instance);
        }

        /// <summary>A popup that edits the project's default note style.</summary>
        public static SceneNoteStylePopup ForDefaults() => new SceneNoteStylePopup();

        public override Vector2 GetWindowSize()
        {
            // PopupWindow asks again every GUI event, so the measured height of the last repaint is used once known.
            float line = EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
            return new Vector2(Width, measuredHeight > 0f ? measuredHeight : 26 * line + 6 * 6f + 12f);
        }

        public override void OnGUI(Rect rect)
        {
            if (!editsDefaults && !AllNotesAlive())
            {
                editorWindow.Close();
                return;
            }

            float oldLabelWidth = EditorGUIUtility.labelWidth;
            bool oldWideMode = EditorGUIUtility.wideMode;
            EditorGUIUtility.labelWidth = LabelWidth;
            EditorGUIUtility.wideMode = true;
            try
            {
                using (new EditorGUILayout.VerticalScope())
                {
                    DrawContents();
                }
                if (Event.current.type == EventType.Repaint)
                {
                    float height = GUILayoutUtility.GetLastRect().yMax + 6f;
                    if (Mathf.Abs(height - measuredHeight) > 0.5f)
                    {
                        measuredHeight = height;
                        editorWindow.Repaint();
                    }
                }
            }
            finally
            {
                EditorGUIUtility.labelWidth = oldLabelWidth;
                EditorGUIUtility.wideMode = oldWideMode;
            }
        }

        private void DrawContents()
        {
            serializedObject.Update();

            string title = editsDefaults ? "Default Note Style" :
                notes.Length == 1 ? $"Note Style: {notes[0].Title}" : $"Note Style: {notes.Length} notes";
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);

            bool show = EditorGUILayout.Toggle(new GUIContent("Show Notes", "UMA/Notes/Show Notes: draw notes in the Scene view."), SceneNoteRenderer.NotesEnabled);
            if (show != SceneNoteRenderer.NotesEnabled)
                SceneNoteRenderer.NotesEnabled = show;

            if (editsDefaults)
                EditorGUILayout.LabelField("Used by every note with Use Default Style on. Saved in ProjectSettings.", EditorStyles.wordWrappedMiniLabel);

            // Style fields come from the notes, or from the defaults (read-only) while the notes use them.
            SerializedObject styleSource = serializedObject;
            bool styleReadOnly = false;
            if (!editsDefaults)
            {
                SerializedProperty useDefault = serializedObject.FindProperty(nameof(SceneNote.UseDefaultStyle));
                EditorGUI.showMixedValue = useDefault.hasMultipleDifferentValues;
                EditorGUI.BeginChangeCheck();
                bool value = EditorGUILayout.Toggle(new GUIContent("Use Default Style",
                    "Draw with the project's default style (UMA > Notes > Edit Default Note Style). Turn off to give the note its own style, starting from the default."),
                    useDefault.boolValue);
                EditorGUI.showMixedValue = false;
                if (EditorGUI.EndChangeCheck())
                    SetUseDefault(value);

                if (useDefault.boolValue || useDefault.hasMultipleDifferentValues)
                {
                    if (defaultsObject == null)
                        defaultsObject = new SerializedObject(SceneNoteDefaults.instance);
                    defaultsObject.Update();
                    if (!useDefault.hasMultipleDifferentValues)
                        styleSource = defaultsObject;
                    styleReadOnly = true;
                }
            }

            EditorGUI.BeginChangeCheck();

            Section(editsDefaults ? "New Notes" : "Box");
            EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(SceneNote.Color)));
            EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(SceneNote.Size)));

            using (new EditorGUI.DisabledScope(styleReadOnly))
                DrawStyle(styleSource.FindProperty(nameof(SceneNote.Style)));

            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                if (editsDefaults)
                    SceneNoteDefaults.instance.SaveIfChanged();
                SceneView.RepaintAll();
            }

            GUILayout.Space(6f);
            if (editsDefaults)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Reset to UMA Defaults", "Put the default style, color and size back to UMA's own.")))
                        ResetDefaults();
                    if (GUILayout.Button(new GUIContent("Use on All Notes", "Turn Use Default Style on for every active note in the open scenes. Undo reverts it.")))
                        UseDefaultOnAllNotes();
                }
            }
            else
            {
                if (styleReadOnly && GUILayout.Button("Edit Default Style..."))
                {
                    Rect buttonRect = GUILayoutUtility.GetLastRect();
                    PopupWindow.Show(buttonRect, ForDefaults());
                    GUIUtility.ExitGUI();
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Reset Style", "Use the project's default style again. The note color and size are kept.")))
                        SetUseDefault(true);
                    if (GUILayout.Button(new GUIContent("Copy to All Notes", "Give every active note in the open scenes this note's style and color. Undo reverts it.")))
                        CopyToAllNotes();
                }
            }
        }

        private static void DrawStyle(SerializedProperty style)
        {
            Section("Text");
            foreach (string field in TextFields)
                EditorGUILayout.PropertyField(style.FindPropertyRelative(field));

            Section("Text Colors");
            SerializedProperty custom = style.FindPropertyRelative(nameof(SceneNoteStyle.CustomTextColors));
            EditorGUILayout.PropertyField(custom);
            using (new EditorGUI.DisabledScope(!custom.boolValue && !custom.hasMultipleDifferentValues))
            {
                EditorGUILayout.PropertyField(style.FindPropertyRelative(nameof(SceneNoteStyle.TitleColor)));
                EditorGUILayout.PropertyField(style.FindPropertyRelative(nameof(SceneNoteStyle.InfoColor)));
            }

            Section("Background");
            EditorGUILayout.PropertyField(style.FindPropertyRelative(nameof(SceneNoteStyle.SolidBackground)));
            SerializedProperty borderWidth = style.FindPropertyRelative(nameof(SceneNoteStyle.BorderWidth));
            EditorGUILayout.PropertyField(borderWidth);
            using (new EditorGUI.DisabledScope(borderWidth.intValue == 0 && !borderWidth.hasMultipleDifferentValues))
                EditorGUILayout.PropertyField(style.FindPropertyRelative(nameof(SceneNoteStyle.BorderColor)));
            EditorGUILayout.PropertyField(style.FindPropertyRelative(nameof(SceneNoteStyle.Padding)));
            EditorGUILayout.PropertyField(style.FindPropertyRelative(nameof(SceneNoteStyle.FitHeightToText)));
        }

        private static void Section(string label)
        {
            GUILayout.Space(6f);
            EditorGUILayout.LabelField(label, EditorStyles.miniBoldLabel);
        }

        private bool AllNotesAlive()
        {
            if (notes == null || notes.Length == 0)
                return false;
            foreach (SceneNote note in notes)
            {
                if (note == null)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Turns the project default on or off for the notes. Turning it off starts each note's own style from the
        /// default, so the note looks the same until it is edited.
        /// </summary>
        private void SetUseDefault(bool useDefault)
        {
            Undo.RecordObjects(notes, useDefault ? "Use Default Note Style" : "Give Note Its Own Style");
            SceneNoteStyle defaults = SceneNoteDefaults.instance.Style;
            foreach (SceneNote note in notes)
            {
                if (note.Style == null)
                    note.Style = new SceneNoteStyle();
                if (!useDefault && note.UseDefaultStyle)
                    note.Style.CopyFrom(defaults);
                note.UseDefaultStyle = useDefault;
                PrefabUtility.RecordPrefabInstancePropertyModifications(note);
            }
            serializedObject.Update();
            SceneView.RepaintAll();
        }

        private void CopyToAllNotes()
        {
            SceneNote source = notes[0];
            List<SceneNote> targets = OtherActiveNotes(source);
            if (targets.Count == 0)
                return;

            Undo.RecordObjects(targets.ToArray(), "Copy Note Style to All Notes");
            foreach (SceneNote note in targets)
            {
                if (note.Style == null)
                    note.Style = new SceneNoteStyle();
                note.Style.CopyFrom(source.Style);
                note.UseDefaultStyle = source.UseDefaultStyle;
                note.Color = source.Color;
                PrefabUtility.RecordPrefabInstancePropertyModifications(note);
            }
            serializedObject.Update();
            SceneView.RepaintAll();
        }

        private void ResetDefaults()
        {
            SceneNoteDefaults defaults = SceneNoteDefaults.instance;
            Undo.RecordObject(defaults, "Reset Default Note Style");
            defaults.ResetToFactory();
            defaults.SaveIfChanged();
            serializedObject.Update();
            SceneView.RepaintAll();
        }

        private void UseDefaultOnAllNotes()
        {
            List<SceneNote> targets = OtherActiveNotes(null);
            targets.RemoveAll(n => n.UseDefaultStyle);
            if (targets.Count == 0)
                return;

            Undo.RecordObjects(targets.ToArray(), "Use Default Note Style on All Notes");
            foreach (SceneNote note in targets)
            {
                note.UseDefaultStyle = true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(note);
            }
            SceneView.RepaintAll();
        }

        private static List<SceneNote> OtherActiveNotes(SceneNote except)
        {
            var result = new List<SceneNote>();
            foreach (SceneNote note in SceneNote.ActiveNotes)
            {
                if (note != null && note != except && note.gameObject.scene.IsValid() && note.gameObject.scene.isLoaded)
                    result.Add(note);
            }
            return result;
        }
    }

    [CustomEditor(typeof(SceneNote)), CanEditMultipleObjects]
    public class SceneNoteEditor : Editor
    {
        private static readonly GUIContent EditStyleContent =
            new GUIContent("Edit Style...", "Fonts, text colors, background and border of the note in the Scene view.");
        private static readonly GUIContent EditDefaultContent =
            new GUIContent("Edit Default Style...", "The project's default note style, used by notes with Use Default Style on.");

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, nameof(SceneNote.Style), nameof(SceneNote.UseDefaultStyle));
            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect styleRect = GUILayoutUtility.GetRect(EditStyleContent, GUI.skin.button);
                Rect defaultRect = GUILayoutUtility.GetRect(EditDefaultContent, GUI.skin.button);
                if (GUI.Button(styleRect, EditStyleContent))
                {
                    var selected = new List<SceneNote>();
                    foreach (Object t in targets)
                    {
                        if (t is SceneNote note)
                            selected.Add(note);
                    }
                    if (selected.Count > 0)
                        PopupWindow.Show(styleRect, new SceneNoteStylePopup(selected.ToArray()));
                }
                if (GUI.Button(defaultRect, EditDefaultContent))
                    PopupWindow.Show(defaultRect, SceneNoteStylePopup.ForDefaults());
            }

            SerializedProperty useDefault = serializedObject.FindProperty(nameof(SceneNote.UseDefaultStyle));
            if (!useDefault.hasMultipleDifferentValues)
                EditorGUILayout.LabelField(useDefault.boolValue ? "Style: project default" : "Style: the note's own", EditorStyles.miniLabel);

            if (!SceneNoteRenderer.NotesEnabled)
                EditorGUILayout.HelpBox("Notes are hidden. Turn them on with UMA > Notes > Show Notes.", MessageType.Info);
        }
    }
}
