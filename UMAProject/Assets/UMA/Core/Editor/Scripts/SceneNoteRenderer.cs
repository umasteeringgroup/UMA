using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UMA
{

    [InitializeOnLoad]
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public static class SceneNoteRenderer
    {
        private const string MENU_PATH = "UMA/Notes/Show Notes";
        private const string EDIT_STYLE_MENU_PATH = "UMA/Notes/Edit Note Style...";
        private const string EDIT_DEFAULT_STYLE_MENU_PATH = "UMA/Notes/Edit Default Note Style...";
        private static bool notesEnabled = false;
        private static bool initialized = false;
        private static GUIStyle titleStyle;
        private static GUIStyle infoStyle;
        private static readonly GUIContent tempContent = new GUIContent();

        // A style popup asked for from the menu: menu items run outside any GUI context, so the popup is
        // shown from the next Scene view GUI event, where it can be placed next to the note.
        // An empty array asks for the default style popup.
        private static SceneNote[] pendingPopupNotes;

        static SceneNoteRenderer()
        {
            // Notes are opt-in because even optimized editor overlays should not affect projects that
            // do not use them. Existing users retain their saved preference.
            notesEnabled = EditorPrefs.GetBool(MENU_PATH, false);
            SceneView.duringSceneGui += OnSceneGUI;

            // Ensure menu checkmark matches state
            Menu.SetChecked(MENU_PATH, notesEnabled);
        }

        /// <summary>Whether notes are drawn in the Scene view (the UMA/Notes/Show Notes menu item).</summary>
        public static bool NotesEnabled
        {
            get => notesEnabled;
            set
            {
                if (notesEnabled == value)
                    return;
                notesEnabled = value;
                EditorPrefs.SetBool(MENU_PATH, notesEnabled);
                Menu.SetChecked(MENU_PATH, notesEnabled);
                SceneView.RepaintAll();
            }
        }

        private static void EnsureInitialized()
        {
            if (initialized)
                return;

            titleStyle = new GUIStyle(EditorStyles.label) { richText = true, fontSize = 12, fontStyle = FontStyle.Bold };
            infoStyle = new GUIStyle(EditorStyles.wordWrappedLabel) { richText = true, fontSize = 10 };

            // Set menu checkmark based on saved state
            Menu.SetChecked(MENU_PATH, notesEnabled);
            initialized = true;
        }


        [MenuItem(MENU_PATH)]
        private static void ToggleNotes()
        {
            NotesEnabled = !notesEnabled;
        }

        [MenuItem("UMA/Notes/Hide Notes")]
        private static void HideNotes()
        {
            NotesEnabled = false;
        }

        [MenuItem(EDIT_STYLE_MENU_PATH)]
        private static void EditSelectedNoteStyle()
        {
            SceneNote[] notes = GetSelectedNotes();
            if (notes.Length == 0)
                return;

            RequestPopup(notes);
        }

        [MenuItem(EDIT_DEFAULT_STYLE_MENU_PATH)]
        private static void EditDefaultNoteStyle()
        {
            RequestPopup(new SceneNote[0]);
        }

        private static void RequestPopup(SceneNote[] notes)
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null)
            {
                Debug.LogWarning("Edit Note Style: open a Scene view first; the style popup opens there.");
                return;
            }

            pendingPopupNotes = notes;
            view.Repaint();
        }

        /// <summary>The style a note is drawn with: the project default or its own.</summary>
        public static SceneNoteStyle GetEffectiveStyle(SceneNote note)
        {
            SceneNoteStyle style = note.UseDefaultStyle ? SceneNoteDefaults.instance.Style : note.Style;
            return style ?? new SceneNoteStyle();
        }

        [MenuItem(EDIT_STYLE_MENU_PATH, true)]
        private static bool EditSelectedNoteStyleValidate()
        {
            return GetSelectedNotes().Length > 0;
        }

        private static SceneNote[] GetSelectedNotes()
        {
            var notes = new List<SceneNote>();
            foreach (GameObject go in Selection.gameObjects)
            {
                if (go != null)
                    notes.AddRange(go.GetComponents<SceneNote>());
            }
            return notes.ToArray();
        }

        /// <summary>
        /// The Scene view GUI rect of a note, the same one it is drawn in. False when the note is behind the camera.
        /// Call inside Handles.BeginGUI.
        /// </summary>
        internal static bool TryGetNoteRect(SceneView view, SceneNote note, out Rect rect)
        {
            rect = default;
            if (view == null || view.camera == null || note == null)
                return false;

            EnsureInitialized();
            Vector3 worldPos = note.transform.position + note.Offset;
            Vector3 viewportPos = view.camera.WorldToViewportPoint(worldPos);
            if (viewportPos.z <= 0f)
                return false;

            SceneNoteStyle style = GetEffectiveStyle(note);
            ApplyTextStyles(style);

            Vector2 guiPos = HandleUtility.WorldToGUIPoint(worldPos);
            float width = Mathf.Max(1f, note.Size.x);
            float height = Mathf.Max(1f, note.Size.y);
            if (style.FitHeightToText)
            {
                float padding = Mathf.Max(0f, style.Padding) + Mathf.Clamp(style.BorderWidth, 0, 8);
                float innerWidth = Mathf.Max(1f, width - padding * 2f);
                tempContent.text = note.Info ?? string.Empty;
                height = padding * 2f + titleStyle.lineHeight + 2f + infoStyle.CalcHeight(tempContent, innerWidth);
                tempContent.text = string.Empty;
            }
            rect = new Rect(guiPos.x - width * 0.5f, guiPos.y - height * 0.5f, width, height);
            return true;
        }

        private static void ApplyTextStyles(SceneNoteStyle style)
        {
            TextAnchor anchor = style.Alignment == SceneNoteAlignment.Center ? TextAnchor.UpperCenter :
                style.Alignment == SceneNoteAlignment.Right ? TextAnchor.UpperRight : TextAnchor.UpperLeft;

            titleStyle.fontSize = Mathf.Clamp(style.TitleFontSize, 6, 48);
            titleStyle.fontStyle = style.TitleFontStyle;
            titleStyle.alignment = anchor;
            titleStyle.normal.textColor = style.CustomTextColors ? style.TitleColor : EditorStyles.label.normal.textColor;

            infoStyle.fontSize = Mathf.Clamp(style.InfoFontSize, 6, 48);
            infoStyle.fontStyle = style.InfoFontStyle;
            infoStyle.alignment = anchor;
            infoStyle.normal.textColor = style.CustomTextColors ? style.InfoColor : EditorStyles.wordWrappedLabel.normal.textColor;
        }

        private static void ShowPendingPopup(SceneView view)
        {
            SceneNote[] notes = pendingPopupNotes;
            pendingPopupNotes = null;

            var live = new List<SceneNote>();
            foreach (SceneNote note in notes)
            {
                if (note != null)
                    live.Add(note);
            }
            bool defaults = notes.Length == 0;
            if (!defaults && live.Count == 0)
                return;

            Handles.BeginGUI();
            try
            {
                if (defaults || !TryGetNoteRect(view, live[0], out Rect rect) ||
                    rect.xMax < 0f || rect.yMax < 0f || rect.xMin > view.position.width || rect.yMin > view.position.height)
                {
                    // The note is off screen: open the popup in the middle of the view.
                    rect = new Rect(view.position.width * 0.5f, view.position.height * 0.3f, 1f, 1f);
                }
                PopupWindow.Show(rect, defaults ? SceneNoteStylePopup.ForDefaults() : new SceneNoteStylePopup(live.ToArray()));
            }
            finally
            {
                Handles.EndGUI();
            }
        }

        private static void OnSceneGUI(SceneView view)
        {
            if (pendingPopupNotes != null && view != null && view == SceneView.lastActiveSceneView &&
                Event.current != null && (Event.current.type == EventType.Layout || Event.current.type == EventType.Repaint))
            {
                ShowPendingPopup(view);
            }

            if (!notesEnabled || view == null || view.camera == null ||
                Event.current == null || Event.current.type != EventType.Repaint)
                return;

            EnsureInitialized();

            var notes = SceneNote.ActiveNotes;
            if (notes == null || notes.Count == 0)
                return;

            Handles.BeginGUI();
            Color originalColor = GUI.color;
            try
            {
                float viewWidth = view.position.width;
                float viewHeight = view.position.height;
                foreach (SceneNote note in notes)
                {
                    if (note == null || !note.isActiveAndEnabled || !note.Visible ||
                        !note.gameObject.scene.IsValid() || !note.gameObject.scene.isLoaded ||
                        SceneVisibilityManager.instance.IsHidden(note.gameObject)) continue;

                    // Also sets titleStyle and infoStyle up for this note.
                    if (!TryGetNoteRect(view, note, out Rect rect)) continue;
                    if (rect.xMax < 0f || rect.yMax < 0f || rect.xMin > viewWidth ||
                        rect.yMin > viewHeight) continue;

                    SceneNoteStyle style = GetEffectiveStyle(note);
                    if (style.SolidBackground)
                    {
                        EditorGUI.DrawRect(rect, note.Color);
                    }
                    else
                    {
                        GUI.color = note.Color;
                        GUI.Box(rect, GUIContent.none);
                        GUI.color = originalColor;
                    }

                    int border = Mathf.Clamp(style.BorderWidth, 0, 8);
                    if (border > 0)
                    {
                        Color bc = style.BorderColor;
                        EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, border), bc);
                        EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - border, rect.width, border), bc);
                        EditorGUI.DrawRect(new Rect(rect.x, rect.y + border, border, rect.height - border * 2f), bc);
                        EditorGUI.DrawRect(new Rect(rect.xMax - border, rect.y + border, border, rect.height - border * 2f), bc);
                    }

                    float padding = Mathf.Max(0f, style.Padding) + border;
                    float titleHeight = titleStyle.lineHeight + 2f;
                    Rect titleRect = new Rect(rect.x + padding, rect.y + padding,
                        Mathf.Max(0f, rect.width - padding * 2f), titleHeight);
                    Rect infoRect = new Rect(titleRect.x, titleRect.yMax,
                        titleRect.width, Mathf.Max(0f, rect.yMax - padding - titleRect.yMax));
                    GUI.Label(titleRect, note.Title ?? string.Empty, titleStyle);
                    GUI.Label(infoRect, note.Info ?? string.Empty, infoStyle);
                }
            }
            finally
            {
                GUI.color = originalColor;
                Handles.EndGUI();
            }
        }
    }
}
