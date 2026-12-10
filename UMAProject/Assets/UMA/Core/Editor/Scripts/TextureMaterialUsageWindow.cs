using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors
{
    /// <summary>
    /// Finds project materials that reference a selected Texture2D and presents
    /// the matches without replacing the user's current Project selection.
    /// </summary>
    public sealed class TextureMaterialUsageWindow : EditorWindow
    {
        private const string MenuPath = "Assets/Find Usage in Material";
        private const float WindowWidth = 720f;
        private const float RowHeight = 58f;
        private const string SavedTexturePrefix = "m_SavedProperties.m_TexEnvs.Array.data[";
        private const string SavedTextureSuffix = ".second.m_Texture";

        /// <summary>
        /// One matching material and the shader properties it assigns the texture to.
        /// </summary>
        [Serializable]
        private sealed class MaterialUsage
        {
            public Material material;
            public List<string> properties = new List<string>();
        }

        [SerializeField] private Texture2D texture;
        [SerializeField] private List<MaterialUsage> usages = new List<MaterialUsage>();
        [SerializeField] private bool searchCompleted;
        [SerializeField] private bool searchCanceled;

        private Vector2 scrollPosition;

        [MenuItem(MenuPath, false, 2011)]
        private static void FindUsageForSelectedTexture()
        {
            Texture2D selectedTexture = GetSelectedProjectTexture();
            if (selectedTexture == null)
            {
                return;
            }

            TextureMaterialUsageWindow window = GetWindow<TextureMaterialUsageWindow>(
                true, "Texture Material Usage", true);
            window.minSize = new Vector2(560f, 220f);
            window.texture = selectedTexture;
            window.RunSearch(true);
            window.CenterOverMainWindow();
            window.ShowUtility();
            window.Focus();
        }

        [MenuItem(MenuPath, true)]
        private static bool ValidateFindUsageForSelectedTexture()
        {
            return GetSelectedProjectTexture() != null;
        }

        private static Texture2D GetSelectedProjectTexture()
        {
            if (Selection.objects == null || Selection.objects.Length != 1)
            {
                return null;
            }

            Texture2D selectedTexture = Selection.activeObject as Texture2D;
            if (selectedTexture == null || !AssetDatabase.Contains(selectedTexture))
            {
                return null;
            }

            return string.IsNullOrEmpty(AssetDatabase.GetAssetPath(selectedTexture))
                ? null
                : selectedTexture;
        }

        private void OnGUI()
        {
            DrawToolbar();

            if (texture == null)
            {
                EditorGUILayout.HelpBox(
                    "The texture used for this search is no longer available.",
                    MessageType.Warning);
                return;
            }

            DrawTextureSummary();
            EditorGUILayout.Space(4f);
            DrawResults();
        }

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("Find Usage in Material", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();

                using (new EditorGUI.DisabledScope(texture == null))
                {
                    if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(64f)))
                    {
                        RunSearch(true);
                    }
                }
            }
        }

        private void DrawTextureSummary()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.ObjectField("Texture", texture, typeof(Texture2D), false);
                }

                string texturePath = AssetDatabase.GetAssetPath(texture);
                EditorGUILayout.LabelField(texturePath, EditorStyles.miniLabel);

                if (searchCompleted)
                {
                    string suffix = usages.Count == 1 ? "material" : "materials";
                    EditorGUILayout.LabelField(
                        $"Found {usages.Count} {suffix} using this texture.",
                        EditorStyles.boldLabel);
                }
            }
        }

        private void DrawResults()
        {
            if (!searchCompleted)
            {
                EditorGUILayout.HelpBox("The material search has not run yet.", MessageType.Info);
                return;
            }

            if (usages.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    searchCanceled
                        ? "The search was canceled before any matching materials were found."
                        : "No material assets use this texture.",
                    searchCanceled ? MessageType.Warning : MessageType.Info);
                return;
            }

            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
            for (int index = 0; index < usages.Count; index++)
            {
                DrawMaterialRow(usages[index]);
            }
            EditorGUILayout.EndScrollView();

            if (searchCanceled)
            {
                EditorGUILayout.HelpBox(
                    "The search was canceled. The list contains only the matches found before cancellation.",
                    MessageType.Warning);
            }
        }

        private static void DrawMaterialRow(MaterialUsage usage)
        {
            Material material = usage?.material;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox, GUILayout.Height(RowHeight)))
            {
                if (material == null)
                {
                    GUILayout.Label("Missing material", EditorStyles.miniLabel);
                    return;
                }

                string path = AssetDatabase.GetAssetPath(material);
                Texture icon = AssetDatabase.GetCachedIcon(path);
                GUILayout.Label(icon, GUILayout.Width(24f), GUILayout.Height(24f));

                using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                {
                    GUILayout.Label(new GUIContent(material.name, path), EditorStyles.boldLabel);
                    GUILayout.Label(new GUIContent(path, path), EditorStyles.miniLabel);
                    string properties = usage.properties == null || usage.properties.Count == 0
                        ? "(unknown)"
                        : string.Join(", ", usage.properties);
                    GUILayout.Label(
                        new GUIContent("Assigned to: " + properties, properties),
                        EditorStyles.miniBoldLabel);
                }

                if (GUILayout.Button("Ping", GUILayout.Width(54f), GUILayout.Height(24f)))
                {
                    EditorGUIUtility.PingObject(material);
                }

                if (GUILayout.Button("Inspect", GUILayout.Width(62f), GUILayout.Height(24f)))
                {
                    QueuePopupInspector(material);
                }
            }
        }

        private static void QueuePopupInspector(Material material)
        {
            // Opening an InspectorWindow while processing an IMGUI event can leave
            // the current view with an invalid GUILayout state. Defer it until the
            // current event is complete.
            EditorApplication.delayCall += () =>
            {
                if (material != null)
                {
                    InspectorUtlity.InspectTarget(material);
                }
            };
        }

        private void RunSearch(bool showProgress)
        {
            usages = FindUsages(texture, showProgress, out searchCanceled);
            searchCompleted = true;
            scrollPosition = Vector2.zero;
            Repaint();
        }

        /// <summary>
        /// Returns every project material or material sub-asset that uses the
        /// supplied texture. Material variants are checked through their resolved
        /// properties, while saved serialized references catch hidden or obsolete
        /// shader properties.
        /// </summary>
        public static List<Material> FindMaterialsUsingTexture(Texture2D targetTexture)
        {
            List<MaterialUsage> found = FindUsages(targetTexture, false, out _);
            List<Material> result = new List<Material>(found.Count);
            for (int index = 0; index < found.Count; index++)
            {
                result.Add(found[index].material);
            }
            return result;
        }

        private static List<MaterialUsage> FindUsages(
            Texture2D targetTexture,
            bool showProgress,
            out bool canceled)
        {
            List<MaterialUsage> matches = new List<MaterialUsage>();
            canceled = false;
            if (targetTexture == null)
            {
                return matches;
            }

            string[] materialGuids = AssetDatabase.FindAssets("t:Material");
            HashSet<string> uniquePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> materialPaths = new List<string>(materialGuids.Length);
            for (int index = 0; index < materialGuids.Length; index++)
            {
                string path = AssetDatabase.GUIDToAssetPath(materialGuids[index]);
                if (!string.IsNullOrEmpty(path) && uniquePaths.Add(path))
                {
                    materialPaths.Add(path);
                }
            }
            materialPaths.Sort(StringComparer.OrdinalIgnoreCase);

            try
            {
                for (int pathIndex = 0; pathIndex < materialPaths.Count; pathIndex++)
                {
                    string path = materialPaths[pathIndex];
                    if (showProgress && (pathIndex & 15) == 0 &&
                        EditorUtility.DisplayCancelableProgressBar(
                            "Find Usage in Material",
                            path,
                            materialPaths.Count == 0 ? 1f : pathIndex / (float)materialPaths.Count))
                    {
                        canceled = true;
                        break;
                    }

                    UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
                    for (int assetIndex = 0; assetIndex < assets.Length; assetIndex++)
                    {
                        Material material = assets[assetIndex] as Material;
                        if (material == null)
                        {
                            continue;
                        }

                        List<string> properties = new List<string>();
                        if (CollectTextureUsage(material, targetTexture, properties))
                        {
                            matches.Add(new MaterialUsage { material = material, properties = properties });
                        }
                    }
                }
            }
            finally
            {
                if (showProgress)
                {
                    EditorUtility.ClearProgressBar();
                }
            }

            matches.Sort(CompareUsages);
            return matches;
        }

        /// <summary>
        /// Tests both resolved shader properties and direct serialized references.
        /// </summary>
        public static bool MaterialUsesTexture(Material material, Texture2D targetTexture)
        {
            return CollectTextureUsage(material, targetTexture, null);
        }

        /// <summary>
        /// Returns the shader properties of the material that hold the texture, as
        /// "_Name (Display Name)". A saved texture slot the shader no longer declares
        /// is marked "(not in shader)"; any other reference is given by its path.
        /// </summary>
        public static List<string> GetTexturePropertiesUsingTexture(Material material, Texture2D targetTexture)
        {
            List<string> properties = new List<string>();
            CollectTextureUsage(material, targetTexture, properties);
            return properties;
        }

        // With a list, adds a label for every place the material holds the
        // texture; without one, stops at the first match.
        private static bool CollectTextureUsage(Material material, Texture2D targetTexture, List<string> labels)
        {
            if (material == null || targetTexture == null)
            {
                return false;
            }

            bool found = false;
            Shader shader = material.shader;
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

            string[] texturePropertyNames = material.GetTexturePropertyNames();
            for (int index = 0; index < texturePropertyNames.Length; index++)
            {
                string name = texturePropertyNames[index];
                if (material.GetTexture(name) != targetTexture)
                {
                    continue;
                }
                if (labels == null)
                {
                    return true;
                }
                found = true;
                if (seen.Add(name))
                {
                    labels.Add(DescribeTextureProperty(shader, name));
                }
            }

            using (SerializedObject serializedMaterial = new SerializedObject(material))
            {
                SerializedProperty property = serializedMaterial.GetIterator();
                while (property.Next(true))
                {
                    if (property.propertyType != SerializedPropertyType.ObjectReference ||
                        property.objectReferenceValue != targetTexture)
                    {
                        continue;
                    }
                    if (labels == null)
                    {
                        return true;
                    }
                    found = true;

                    string name = GetSavedTexturePropertyName(serializedMaterial, property.propertyPath);
                    string key = name ?? property.propertyPath;
                    if (seen.Add(key))
                    {
                        labels.Add(name != null ? DescribeTextureProperty(shader, name) : property.propertyPath);
                    }
                }
            }

            return found;
        }

        private static string DescribeTextureProperty(Shader shader, string name)
        {
            int index = shader != null ? shader.FindPropertyIndex(name) : -1;
            if (index < 0)
            {
                return name + " (not in shader)";
            }

            string description = shader.GetPropertyDescription(index);
            return string.IsNullOrEmpty(description) || description == name
                ? name
                : $"{name} ({description})";
        }

        // Saved texture slots are serialized as name/texture pairs:
        // m_SavedProperties.m_TexEnvs.Array.data[i].first / .second.m_Texture.
        private static string GetSavedTexturePropertyName(SerializedObject serializedMaterial, string propertyPath)
        {
            if (!propertyPath.StartsWith(SavedTexturePrefix, StringComparison.Ordinal) ||
                !propertyPath.EndsWith(SavedTextureSuffix, StringComparison.Ordinal))
            {
                return null;
            }

            string entryPath = propertyPath.Substring(0, propertyPath.Length - SavedTextureSuffix.Length);
            SerializedProperty nameProperty = serializedMaterial.FindProperty(entryPath + ".first");
            return nameProperty != null && nameProperty.propertyType == SerializedPropertyType.String
                ? nameProperty.stringValue
                : null;
        }

        private static int CompareUsages(MaterialUsage left, MaterialUsage right)
        {
            return CompareMaterials(left?.material, right?.material);
        }

        private static int CompareMaterials(Material left, Material right)
        {
            if (left == right)
            {
                return 0;
            }
            if (left == null)
            {
                return 1;
            }
            if (right == null)
            {
                return -1;
            }

            int pathComparison = string.Compare(
                AssetDatabase.GetAssetPath(left),
                AssetDatabase.GetAssetPath(right),
                StringComparison.OrdinalIgnoreCase);
            return pathComparison != 0
                ? pathComparison
                : string.Compare(left.name, right.name, StringComparison.OrdinalIgnoreCase);
        }

        private void CenterOverMainWindow()
        {
            float requestedHeight = Mathf.Clamp(150f + usages.Count * (RowHeight + 4f), 220f, 680f);
            Rect mainWindow = EditorGUIUtility.GetMainWindowPosition();
            position = new Rect(
                mainWindow.center.x - WindowWidth * 0.5f,
                mainWindow.center.y - requestedHeight * 0.5f,
                WindowWidth,
                requestedHeight);
        }
    }
}
