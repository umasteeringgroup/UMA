using UnityEditor;

namespace UMA.Editors
{
    /// <summary>
    /// Reads what is selected in the Project window, for the folder commands of the Assets > UMA menu.
    /// </summary>
    public static class UMAProjectSelection
    {
        /// <summary>
        /// The asset path of the one folder selected in the Project window, or null when the selection is
        /// not exactly one folder.
        /// </summary>
        /// <remarks>
        /// A folder picked in the folder tree (left pane) of the two-column Project window is only in
        /// <see cref="Selection.assetGUIDs"/>; <see cref="Selection.activeObject"/> stays null for it, so a check
        /// of the active object alone leaves folder commands disabled there.
        /// </remarks>
        public static string GetSelectedFolder()
        {
            string path = null;
            string[] guids = Selection.assetGUIDs;
            if (guids != null && guids.Length == 1)
            {
                path = AssetDatabase.GUIDToAssetPath(guids[0]);
            }
            else if (guids == null || guids.Length == 0)
            {
                UnityEngine.Object selected = Selection.activeObject;
                path = selected != null ? AssetDatabase.GetAssetPath(selected) : null;
            }
            return !string.IsNullOrEmpty(path) && AssetDatabase.IsValidFolder(path) ? path : null;
        }
    }
}
