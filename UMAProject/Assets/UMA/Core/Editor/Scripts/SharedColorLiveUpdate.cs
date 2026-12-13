using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UMA.CharacterSystem;
using UMA.CharacterSystem.Editors;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors
{
    /// <summary>
    /// "Live color updates". A Table button on an avatar's color row connects that row to the color table it opens.
    /// While the option is on, the table color being edited is put on that row's color and the character is rebuilt,
    /// so the edit shows on the character as it is made.
    /// </summary>
    // No FilePath: the connections hold scene avatars and belong to the Editor session. A ScriptableSingleton keeps
    // them through a script reload, so a table that is still open goes on updating its avatar.
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    internal sealed class SharedColorLiveUpdate : ScriptableSingleton<SharedColorLiveUpdate>
    {
        private const string EnabledPref = "UMA.SharedColors.LiveColorUpdates";

        private static readonly GUIContent AvatarToggle = new GUIContent("Live color updates",
            "While you edit a color table opened with a Table button below, the color you are editing is put on that row's color and the character is rebuilt, so the change shows as you make it. The avatar keeps the color.");

        [Serializable]
        private sealed class Connection
        {
            public SharedColorTable table;
            public DynamicCharacterAvatar avatar;
            public string colorName;
            // The table entry the avatar shows; followed when several entries change at once.
            public int liveIndex = -1;
            // The avatar color as last seen here, to tell after an undo whether the character needs a rebuild.
            public string avatarSignature;
            [NonSerialized] public string[] signatures;
            [NonSerialized] public int dirtyCount;
        }

        [SerializeField] private List<Connection> connections = new List<Connection>();

        private static bool enabledRead;
        private static bool enabled;

        /// <summary>The option, kept in the Editor's preferences. Off by default.</summary>
        internal static bool Enabled
        {
            get
            {
                if (!enabledRead)
                {
                    enabled = EditorPrefs.GetBool(EnabledPref, false);
                    enabledRead = true;
                }
                return enabled;
            }
            set
            {
                enabled = value;
                enabledRead = true;
                EditorPrefs.SetBool(EnabledPref, value);
            }
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
        }

        /// <summary>The check box in an avatar's Colors section.</summary>
        internal static void DrawAvatarToggle()
        {
            bool changed = GUI.changed;
            bool value = EditorGUILayout.Toggle(AvatarToggle, Enabled);
            if (value != Enabled) Enabled = value;
            GUI.changed = changed; // An Editor preference, not an edit of the avatar.
        }

        /// <summary>
        /// The same check box in the color table's Inspector, naming the avatar color the table is connected to.
        /// Draws nothing for a table that was not opened with a Table button.
        /// </summary>
        internal static void DrawTableToggle(SharedColorTable table)
        {
            Connection connection = instance.Find(table);
            if (connection == null) return;
            bool changed = GUI.changed;
            var label = new GUIContent("Live color updates: " + connection.colorName + " on " + connection.avatar.name,
                "The color you edit in this table is put on this avatar color and the character is rebuilt, so the change shows as you make it. The avatar keeps the color. The avatar's Table button made this connection.");
            bool value = EditorGUILayout.ToggleLeft(label, Enabled);
            if (value != Enabled) Enabled = value;
            GUI.changed = changed;
        }

        /// <summary>
        /// Connects a table to the avatar color whose Table button opened it. A table has one connection: the row
        /// whose button was pressed last.
        /// </summary>
        internal void Connect(SharedColorTable table, DynamicCharacterAvatar avatar, string colorName)
        {
            if (table == null || avatar == null || string.IsNullOrEmpty(colorName)) return;
            connections.RemoveAll(entry => entry.table == null || entry.avatar == null || entry.table == table);
            connections.Add(new Connection
            {
                table = table,
                avatar = avatar,
                colorName = colorName,
                avatarSignature = Signature(AvatarColor(avatar, colorName, out _))
            });
        }

        internal bool TryGetTarget(SharedColorTable table, out DynamicCharacterAvatar avatar, out string colorName)
        {
            Connection connection = Find(table);
            avatar = connection?.avatar;
            colorName = connection?.colorName;
            return connection != null;
        }

        private Connection Find(SharedColorTable table)
        {
            if (table == null) return null;
            for (int i = connections.Count - 1; i >= 0; i--)
            {
                Connection connection = connections[i];
                // The avatar's scene was closed, or the table was deleted.
                if (connection.table == null || connection.avatar == null) connections.RemoveAt(i);
                else if (connection.table == table) return connection;
            }
            return null;
        }

        /// <summary>
        /// Called by the table's Inspector after it has drawn. Finds the color that was edited since the last call
        /// and shows it on the connected avatar. Returns true when the avatar's color was changed.
        /// </summary>
        internal bool TableDrawn(SharedColorTable table, bool guiChanged)
        {
            Connection connection = Find(table);
            if (connection == null) return false;
            if (!Enabled || table.colors == null)
            {
                // Edits made while the option is off are not shown when it is turned on again.
                connection.signatures = null;
                return false;
            }
            int dirtyCount = EditorUtility.GetDirtyCount(table);
            if (connection.signatures != null && !guiChanged && dirtyCount == connection.dirtyCount) return false;
            connection.dirtyCount = dirtyCount;
            string[] before = connection.signatures;
            string[] after = new string[table.colors.Length];
            for (int i = 0; i < after.Length; i++) after[i] = Signature(table.colors[i]);
            connection.signatures = after;
            if (before == null) return false; // First look at the table: nothing to compare with yet.
            int edited = EditedEntry(before, after, ref connection.liveIndex);
            return edited >= 0 && Apply(connection, table.colors[edited]);
        }

        /// <summary>
        /// The table entry to show on the avatar after the table went from <paramref name="before"/> to
        /// <paramref name="after"/>, or -1 for none. One edited entry is the one to show. When entries were added,
        /// removed or moved, nothing is shown and <paramref name="liveIndex"/> (the entry shown last) follows its
        /// entry. When several were edited at once (a paste, a channel count change), the entry shown last is shown
        /// again if it is one of them.
        /// </summary>
        internal static int EditedEntry(string[] before, string[] after, ref int liveIndex)
        {
            string live = liveIndex >= 0 && liveIndex < before.Length ? before[liveIndex] : null;
            if (before.Length == after.Length)
            {
                int changed = 0;
                int first = -1;
                for (int i = 0; i < after.Length; i++)
                {
                    if (before[i] == after[i]) continue;
                    changed++;
                    if (first < 0) first = i;
                }
                if (changed == 0) return -1;
                if (changed == 1)
                {
                    liveIndex = first;
                    return first;
                }
                if (!SameEntries(before, after))
                    return live != null && live != after[liveIndex] ? liveIndex : -1;
            }
            liveIndex = live != null ? Array.IndexOf(after, live) : -1;
            return -1;
        }

        private static bool SameEntries(string[] before, string[] after)
        {
            var a = (string[])before.Clone();
            var b = (string[])after.Clone();
            Array.Sort(a, StringComparer.Ordinal);
            Array.Sort(b, StringComparer.Ordinal);
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        private static bool Apply(Connection connection, OverlayColorData entry)
        {
            DynamicCharacterAvatar avatar = connection.avatar;
            OverlayColorData current = AvatarColor(avatar, connection.colorName, out int index);
            if (entry == null || current == null) return false;
            if (Signature(current) == Signature(entry)) return false;
            Undo.RecordObject(avatar, "Live shared color update");
            var copy = DynamicCharacterAvatarEditor.CopyPaletteColor(current, entry);
            avatar.characterColors._colors[index] = copy;
            connection.avatarSignature = Signature(copy);
            EditorUtility.SetDirty(avatar);
            PrefabUtility.RecordPrefabInstancePropertyModifications(avatar);
            Rebuild(avatar);
            return true;
        }

        private static OverlayColorData AvatarColor(DynamicCharacterAvatar avatar, string colorName, out int index)
        {
            index = -1;
            var colors = avatar != null && avatar.characterColors != null ? avatar.characterColors._colors : null;
            if (colors == null) return null;
            index = colors.FindIndex(color => color != null && color.name == colorName);
            return index >= 0 ? colors[index] : null;
        }

        private static void Rebuild(DynamicCharacterAvatar avatar)
        {
            if (Application.isPlaying) avatar.UpdateColors(true);
            // The avatar's own queued edit-time build: one build however many edits arrive before it runs, and it
            // respects the toolbar's pause. Skipped, as in the avatar's Inspector, for a prefab asset and for an
            // avatar with Editor Time Generation off.
            else if (avatar.editorTimeGeneration && avatar.gameObject.scene.IsValid() && avatar.gameObject.activeInHierarchy)
                avatar.GenerateSingleUMA();
            InspectorUtlity.RepaintAllInspectors();
        }

        private void OnUndoRedo()
        {
            if (!Enabled) return;
            for (int i = connections.Count - 1; i >= 0; i--)
            {
                Connection connection = connections[i];
                if (connection.table == null || connection.avatar == null)
                {
                    connections.RemoveAt(i);
                    continue;
                }
                // An undo puts the table and the avatar's color back together (they are recorded in one step), so
                // the color must not be written again: that would discard the redo. Take the table as it is now
                // and rebuild the character when its color is another one.
                connection.signatures = null;
                string signature = Signature(AvatarColor(connection.avatar, connection.colorName, out _));
                if (signature == connection.avatarSignature) continue;
                connection.avatarSignature = signature;
                Rebuild(connection.avatar);
            }
        }

        /// <summary>
        /// A hash of what a color looks like on a character: display color, channel colors and shader parameters.
        /// The name and the Inspector's own state (selection, foldouts, base color flag) are left out, so renaming
        /// or ticking a color is not an edit of it.
        /// </summary>
        internal static string Signature(OverlayColorData color)
        {
            if (color == null) return string.Empty;
            var text = new StringBuilder(192);
            text.Append(color.showDisplayColor ? 'D' : 'd');
            Append(text, color.displayColor);
            text.Append('|');
            if (color.channelMask != null)
                foreach (Color channel in color.channelMask) Append(text, channel);
            text.Append('|');
            if (color.channelAdditiveMask != null)
                foreach (Color channel in color.channelAdditiveMask) Append(text, channel);
            text.Append('|');
            // A block with nothing in it is the same as none: copying a color always gives the copy a block.
            UMAMaterialPropertyBlock block = color.PropertyBlock;
            if (block != null && (block.alwaysUpdate || block.alwaysUpdateParms ||
                (block.shaderProperties != null && block.shaderProperties.Count > 0)))
                text.Append(JsonUtility.ToJson(block));
            // The text of a color with shader parameters runs to several thousand characters; keep its hash.
            return Hash128.Compute(text.ToString()).ToString();
        }

        private static void Append(StringBuilder text, Color color)
        {
            for (int component = 0; component < 4; component++)
                text.Append(color[component].ToString("R", CultureInfo.InvariantCulture)).Append(',');
        }
    }
}
