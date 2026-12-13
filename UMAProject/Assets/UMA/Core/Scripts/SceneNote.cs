using System;
using System.Collections.Generic;
using UnityEngine;

namespace UMA
{
    public enum SceneNoteAlignment
    {
        Left,
        Center,
        Right
    }

    /// <summary>
    /// How a <see cref="SceneNote"/> is drawn in the Scene view. Stored on the note, so it is saved with the scene,
    /// and in the project's default note style. The field defaults reproduce the original note look (Editor box
    /// tinted by the note color, Editor label colors).
    /// </summary>
    [Serializable]
    public class SceneNoteStyle
    {
        [Range(6, 48)] public int TitleFontSize = 12;
        public FontStyle TitleFontStyle = FontStyle.Bold;
        [Range(6, 48)] public int InfoFontSize = 10;
        public FontStyle InfoFontStyle = FontStyle.Normal;
        public SceneNoteAlignment Alignment = SceneNoteAlignment.Left;

        [Tooltip("Use the colors below for the text instead of the Editor's label colors.")]
        public bool CustomTextColors = false;
        public Color TitleColor = Color.white;
        public Color InfoColor = Color.white;

        [Tooltip("Fill the note with its color instead of tinting the Editor box.")]
        public bool SolidBackground = false;
        [Range(0, 8)] public int BorderWidth = 0;
        public Color BorderColor = Color.black;
        [Range(0, 32)] public float Padding = 4f;

        [Tooltip("Size the note's height to its text instead of using the note's Size.y.")]
        public bool FitHeightToText = false;

        public void CopyFrom(SceneNoteStyle other)
        {
            if (other == null)
                return;
            TitleFontSize = other.TitleFontSize;
            TitleFontStyle = other.TitleFontStyle;
            InfoFontSize = other.InfoFontSize;
            InfoFontStyle = other.InfoFontStyle;
            Alignment = other.Alignment;
            CustomTextColors = other.CustomTextColors;
            TitleColor = other.TitleColor;
            InfoColor = other.InfoColor;
            SolidBackground = other.SolidBackground;
            BorderWidth = other.BorderWidth;
            BorderColor = other.BorderColor;
            Padding = other.Padding;
            FitHeightToText = other.FitHeightToText;
        }
    }

    [ExecuteAlways]
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public class SceneNote : MonoBehaviour
    {
        private static readonly HashSet<SceneNote> activeNotes = new HashSet<SceneNote>();

        /// <summary>Active notes maintained without scanning every object in loaded scenes.</summary>
        public static IReadOnlyCollection<SceneNote> ActiveNotes => activeNotes;

        public string Title = "Note";
        [TextArea(3, 6)]
        public string Info = "Details...";
        public Color Color = Color.yellow;

        public Vector2 Size = new Vector2(200, 80);
        public Vector3 Offset = new Vector3(0, 2, 0);

        public bool Visible = true;

        /// <summary>
        /// Draw the note with the project's default style (UMA/Notes/Edit Default Note Style) instead of <see cref="Style"/>.
        /// </summary>
        public bool UseDefaultStyle = true;

        /// <summary>
        /// Fonts, text colors, background and border, used when <see cref="UseDefaultStyle"/> is off.
        /// Edited with the note Inspector's Edit Style popup.
        /// </summary>
        public SceneNoteStyle Style = new SceneNoteStyle();

        private void OnEnable()
        {
            activeNotes.Add(this);
        }

        private void OnDisable()
        {
            activeNotes.Remove(this);
        }

        private void OnDestroy()
        {
            activeNotes.Remove(this);
        }
    }
}
