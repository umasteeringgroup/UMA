using UnityEditor;
using UnityEngine;

namespace UMA
{
    /// <summary>
    /// The project's default Scene note style, saved in ProjectSettings so it is shared through version control.
    /// Notes with <see cref="SceneNote.UseDefaultStyle"/> on are drawn with it; Color and Size are given to notes
    /// when they are added. Edited with UMA/Notes/Edit Default Note Style.
    /// </summary>
    [FilePath("ProjectSettings/UMASceneNoteDefaults.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class SceneNoteDefaults : ScriptableSingleton<SceneNoteDefaults>
    {
        public Color Color = Color.yellow;
        public Vector2 Size = new Vector2(200, 80);
        public SceneNoteStyle Style = new SceneNoteStyle();

        [System.NonSerialized] private string savedJson;

        private void OnEnable()
        {
            // ScriptableSingleton instances are HideAndDontSave, which includes NotEditable.
            hideFlags &= ~HideFlags.NotEditable;
            if (Style == null)
                Style = new SceneNoteStyle();
            savedJson = EditorJsonUtility.ToJson(this);
            Undo.undoRedoPerformed -= SaveIfChanged;
            Undo.undoRedoPerformed += SaveIfChanged;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= SaveIfChanged;
        }

        /// <summary>Writes the file when the defaults differ from what was last saved (also after Undo/Redo).</summary>
        public void SaveIfChanged()
        {
            string json = EditorJsonUtility.ToJson(this);
            if (json == savedJson)
                return;
            savedJson = json;
            Save(true);
            SceneView.RepaintAll();
        }

        public void ResetToFactory()
        {
            Color = Color.yellow;
            Size = new Vector2(200, 80);
            Style = new SceneNoteStyle();
        }

        // New notes start with the project's color and size. Style needs nothing: UseDefaultStyle is on.
        [InitializeOnLoadMethod]
        private static void HookNewNotes()
        {
            ObjectFactory.componentWasAdded -= OnComponentAdded;
            ObjectFactory.componentWasAdded += OnComponentAdded;
        }

        private static void OnComponentAdded(Component component)
        {
            if (component is SceneNote note)
            {
                SceneNoteDefaults defaults = instance;
                note.Color = defaults.Color;
                note.Size = defaults.Size;
                note.UseDefaultStyle = true;
                note.Style.CopyFrom(defaults.Style);
            }
        }
    }
}
