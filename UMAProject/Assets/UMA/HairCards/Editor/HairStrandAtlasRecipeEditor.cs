using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace UMA.HairCards.Editor
{
    [CustomEditor(typeof(HairStrandAtlasRecipeAsset))]
    internal sealed class HairStrandAtlasRecipeEditor : UnityEditor.Editor
    {
        private enum PreviewChannel { AlbedoAlpha, Alpha, Normal, AO, RootId, Flow }
        private static readonly GUIContent[] ChannelNames =
        {
            new GUIContent("Albedo + Alpha"), new GUIContent("Alpha"), new GUIContent("Normal"),
            new GUIContent("AO"), new GUIContent("Root / ID"), new GUIContent("Flow")
        };
        private static readonly int[] Sizes = { 256, 512, 1024, 2048, 4096 };
        private const int PreviewMaxSize = 512;
        private const double PreviewDelay = 0.3;

        private SerializedProperty settings, width, height, padding, supersample, strips, output;
        private HairStrandAtlasBake previewBake;
        private string previewProblem;
        private string bakedJson, pendingJson;
        private double changedAt, lastCheck;
        private Texture2D previewTexture, checker;
        private PreviewChannel channel;
        private PreviewChannel shownChannel = (PreviewChannel)(-1);

        private HairStrandAtlasRecipeAsset Recipe => (HairStrandAtlasRecipeAsset)target;

        private void OnEnable()
        {
            settings = serializedObject.FindProperty(nameof(HairStrandAtlasRecipeAsset.settings));
            width = settings.FindPropertyRelative(nameof(HairStrandAtlasSettings.width));
            height = settings.FindPropertyRelative(nameof(HairStrandAtlasSettings.height));
            padding = settings.FindPropertyRelative(nameof(HairStrandAtlasSettings.padding));
            supersample = settings.FindPropertyRelative(nameof(HairStrandAtlasSettings.supersample));
            strips = settings.FindPropertyRelative(nameof(HairStrandAtlasSettings.strips));
            output = serializedObject.FindProperty(nameof(HairStrandAtlasRecipeAsset.output));
            EditorApplication.update += UpdatePreview;
        }

        private void OnDisable()
        {
            EditorApplication.update -= UpdatePreview;
            if (previewTexture != null) DestroyImmediate(previewTexture);
            if (checker != null) DestroyImmediate(checker);
            previewTexture = checker = null;
            previewBake = null;
        }

        public override void OnInspectorGUI()
        {
            var recipe = Recipe;
            if (recipe.settings == null) { Undo.RecordObject(recipe, "Create Strand Settings"); recipe.settings = new HairStrandAtlasSettings(); }
            serializedObject.Update();

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Start from");
                foreach (HairStrandStyle style in Enum.GetValues(typeof(HairStrandStyle)))
                    if (GUILayout.Button(style.ToString())) { StartFrom(style); GUIUtility.ExitGUI(); }
            }
            EditorGUILayout.LabelField("Style: " + recipe.style, EditorStyles.miniLabel);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Atlas", EditorStyles.boldLabel);
            SizePopup(width, "Width");
            SizePopup(height, "Height");
            EditorGUILayout.PropertyField(padding);
            EditorGUILayout.PropertyField(supersample);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Strips", EditorStyles.boldLabel);
            DrawStrips();

            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space();
            DrawPreview();

            EditorGUILayout.Space();
            DrawBake();
        }

        private void StartFrom(HairStrandStyle style)
        {
            var recipe = Recipe;
            serializedObject.ApplyModifiedProperties();
            if (recipe.settings?.strips != null && recipe.settings.strips.Count > 0 &&
                !EditorUtility.DisplayDialog("Replace Strips?", "Replace the atlas settings and all " + recipe.settings.strips.Count +
                    " strips with the " + style + " library set? Undo restores them. Baked textures change only when you bake again.", "Replace", "Cancel"))
                return;
            Undo.RecordObject(recipe, "Start Strand Recipe From " + style);
            recipe.style = style;
            recipe.settings = HairStrandLibrary.Create(style) ?? new HairStrandAtlasSettings();
            EditorUtility.SetDirty(recipe);
            serializedObject.Update();
        }

        private static void SizePopup(SerializedProperty property, string label)
        {
            int value = property.intValue;
            int[] sizes = Sizes.Contains(value) ? Sizes : Sizes.Concat(new[] { value }).OrderBy(s => s).ToArray();
            string[] names = sizes.Select(s => s.ToString()).ToArray();
            EditorGUI.BeginChangeCheck();
            int chosen = EditorGUILayout.IntPopup(label, value, names, sizes);
            if (EditorGUI.EndChangeCheck()) property.intValue = chosen;
        }

        private void DrawStrips()
        {
            int remove = -1, duplicate = -1;
            for (int i = 0; i < strips.arraySize; i++)
            {
                SerializedProperty strip = strips.GetArrayElementAtIndex(i);
                SerializedProperty name = strip.FindPropertyRelative(nameof(HairStrandStrip.name));
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        strip.isExpanded = EditorGUILayout.Foldout(strip.isExpanded, "Strip " + (i + 1) + ": " + name.stringValue, true);
                        if (GUILayout.Button("Duplicate", EditorStyles.miniButton, GUILayout.Width(70))) duplicate = i;
                        if (GUILayout.Button("Remove", EditorStyles.miniButton, GUILayout.Width(60))) remove = i;
                    }
                    if (!strip.isExpanded) continue;
                    EditorGUI.indentLevel++;
                    SerializedProperty child = strip.Copy();
                    SerializedProperty end = strip.GetEndProperty();
                    bool enter = true;
                    while (child.NextVisible(enter) && !SerializedProperty.EqualContents(child, end))
                    {
                        enter = false;
                        if (child.name == nameof(HairStrandStrip.tags)) TagsField(child);
                        else EditorGUILayout.PropertyField(child, true);
                    }
                    EditorGUI.indentLevel--;
                }
            }
            if (duplicate >= 0)
            {
                strips.InsertArrayElementAtIndex(duplicate);
                SerializedProperty copy = strips.GetArrayElementAtIndex(duplicate + 1);
                copy.FindPropertyRelative(nameof(HairStrandStrip.name)).stringValue += " copy";
                copy.FindPropertyRelative(nameof(HairStrandStrip.seed)).intValue += 1;
                copy.isExpanded = true;
            }
            if (remove >= 0) strips.DeleteArrayElementAtIndex(remove);
            if (GUILayout.Button("Add strip"))
            {
                serializedObject.ApplyModifiedProperties();
                var recipe = Recipe;
                Undo.RecordObject(recipe, "Add Strand Strip");
                recipe.settings.strips ??= new System.Collections.Generic.List<HairStrandStrip>();
                recipe.settings.strips.Add(new HairStrandStrip { name = "Strip " + (recipe.settings.strips.Count + 1), seed = recipe.settings.strips.Count + 1 });
                EditorUtility.SetDirty(recipe);
                serializedObject.Update();
                strips.GetArrayElementAtIndex(strips.arraySize - 1).isExpanded = true;
            }
        }

        private static void TagsField(SerializedProperty tags)
        {
            string joined = string.Join(", ", Enumerable.Range(0, tags.arraySize).Select(i => tags.GetArrayElementAtIndex(i).stringValue));
            EditorGUI.BeginChangeCheck();
            string edited = EditorGUILayout.DelayedTextField(new GUIContent("Tags", tags.tooltip), joined);
            if (!EditorGUI.EndChangeCheck()) return;
            string[] parts = edited.Split(',').Select(t => t.Trim()).Where(t => t.Length > 0).ToArray();
            tags.arraySize = parts.Length;
            for (int i = 0; i < parts.Length; i++) tags.GetArrayElementAtIndex(i).stringValue = parts[i];
        }

        private void UpdatePreview()
        {
            var recipe = target as HairStrandAtlasRecipeAsset;
            if (recipe == null || recipe.settings == null) return;
            double now = EditorApplication.timeSinceStartup;
            if (now - lastCheck < 0.1) return;
            lastCheck = now;
            string json = JsonUtility.ToJson(recipe.settings);
            if (json == bakedJson) { pendingJson = null; return; }
            if (json != pendingJson) { pendingJson = json; changedAt = EditorApplication.timeSinceStartup; return; }
            if (EditorApplication.timeSinceStartup - changedAt < PreviewDelay) return;
            bakedJson = json; pendingJson = null;
            BakePreview(json);
            Repaint();
        }

        private void BakePreview(string json)
        {
            previewBake = null; previewProblem = null;
            shownChannel = (PreviewChannel)(-1);
            HairStrandAtlasSettings preview = JsonUtility.FromJson<HairStrandAtlasSettings>(json);
            if (preview?.strips == null || preview.strips.Count == 0) { previewProblem = "Add strips to see a preview."; return; }
            float scale = Mathf.Min(1f, PreviewMaxSize / (float)Mathf.Max(1, Mathf.Max(preview.width, preview.height)));
            preview.width = Mathf.Max(64, Mathf.RoundToInt(preview.width * scale));
            preview.height = Mathf.Max(64, Mathf.RoundToInt(preview.height * scale));
            preview.padding = Mathf.RoundToInt(preview.padding * scale);
            preview.supersample = 1;
            HairStrandAtlasBake bake;
            try { bake = HairStrandTextureBaker.Bake(preview); }
            catch (Exception e) { previewProblem = "Preview bake failed: " + e.Message; return; }
            if (!HairStrandAtlasWriter.IsUsable(bake, preview.strips.Count, out string problem)) { previewProblem = "Nothing baked: " + problem + "."; return; }
            previewBake = bake;
        }

        private void DrawPreview()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Preview", EditorStyles.boldLabel, GUILayout.Width(60));
                channel = (PreviewChannel)EditorGUILayout.IntPopup((int)channel, ChannelNames, Enumerable.Range(0, ChannelNames.Length).ToArray());
            }
            if (pendingJson != null && previewBake == null && previewProblem == null) { EditorGUILayout.HelpBox("Baking preview…", MessageType.None); return; }
            if (previewBake == null) { EditorGUILayout.HelpBox(previewProblem ?? "Baking preview…", MessageType.Info); return; }
            if (shownChannel != channel || previewTexture == null) BuildPreviewTexture();

            float viewWidth = EditorGUIUtility.currentViewWidth - 40f;
            float aspect = previewBake.width / (float)previewBake.height;
            float h = Mathf.Min(PreviewMaxSize, viewWidth / aspect), w = h * aspect;
            Rect area = GUILayoutUtility.GetRect(viewWidth, h);
            Rect rect = new Rect(area.x + (area.width - w) * 0.5f, area.y, w, h);
            if (Event.current.type != EventType.Repaint) return;
            if (channel == PreviewChannel.AlbedoAlpha)
            {
                EnsureChecker();
                GUI.DrawTextureWithTexCoords(rect, checker, new Rect(0, 0, rect.width / 16f, rect.height / 16f));
                GUI.DrawTexture(rect, previewTexture, ScaleMode.StretchToFill, true);
            }
            else GUI.DrawTexture(rect, previewTexture, ScaleMode.StretchToFill, false);
            Color outline = new Color(1f, 0.6f, 0.1f, 0.8f);
            if (previewBake.stripRects != null)
                foreach (Rect uv in previewBake.stripRects)
                {
                    Rect r = new Rect(rect.x + uv.x * rect.width, rect.y + (1f - uv.yMax) * rect.height, uv.width * rect.width, uv.height * rect.height);
                    EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 1), outline); EditorGUI.DrawRect(new Rect(r.x, r.yMax - 1, r.width, 1), outline);
                    EditorGUI.DrawRect(new Rect(r.x, r.y, 1, r.height), outline); EditorGUI.DrawRect(new Rect(r.xMax - 1, r.y, 1, r.height), outline);
                }
        }

        private void BuildPreviewTexture()
        {
            int w = previewBake.width, h = previewBake.height;
            if (previewTexture == null || previewTexture.width != w || previewTexture.height != h)
            {
                if (previewTexture != null) DestroyImmediate(previewTexture);
                previewTexture = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
                { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Strand Preview" };
            }
            var pixels = new Color32[w * h];
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 c;
                switch (channel)
                {
                    case PreviewChannel.AlbedoAlpha: c = previewBake.albedo[i]; break;
                    case PreviewChannel.Alpha: { byte a = previewBake.albedo[i].a; c = new Color32(a, a, a, 255); break; }
                    case PreviewChannel.Normal: c = previewBake.normal[i]; c.a = 255; break;
                    case PreviewChannel.AO: { byte r = previewBake.occlusion[i].r; c = new Color32(r, r, r, 255); break; }
                    case PreviewChannel.RootId: c = previewBake.strandId[i]; c.b = 0; c.a = 255; break;
                    default: c = previewBake.flow[i]; c.b = 0; c.a = 255; break;
                }
                pixels[i] = c;
            }
            previewTexture.SetPixels32(pixels);
            previewTexture.Apply(false);
            shownChannel = channel;
        }

        private void EnsureChecker()
        {
            if (checker != null) return;
            checker = new Texture2D(2, 2, TextureFormat.RGBA32, false, true)
            { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point, name = "Strand Preview Checker" };
            Color32 a = new Color32(90, 90, 90, 255), b = new Color32(140, 140, 140, 255);
            checker.SetPixels32(new[] { a, b, b, a });
            checker.Apply(false);
        }

        private void DrawBake()
        {
            var recipe = Recipe;
            string folder = HairStrandAtlasWriter.RecipeFolder(recipe);
            using (new EditorGUI.DisabledScope(folder == null || recipe.settings?.strips == null || recipe.settings.strips.Count == 0))
                if (GUILayout.Button("Bake Atlas", GUILayout.Height(26)))
                {
                    serializedObject.ApplyModifiedProperties();
                    HairAtlasProfileAsset atlas = HairStrandAtlasWriter.BakeRecipe(recipe);
                    if (atlas != null) EditorGUIUtility.PingObject(atlas);
                    else EditorUtility.DisplayDialog("Nothing Baked", "The strand baker returned no pixels for these settings. No files were written.", "OK");
                    serializedObject.Update();
                    GUIUtility.ExitGUI();
                }
            if (folder != null)
            {
                string atlasPath = recipe.output != null ? AssetDatabase.GetAssetPath(recipe.output) : HairStrandAtlasWriter.AtlasPath(folder, recipe.name);
                EditorGUILayout.HelpBox("Writes " + folder + "/" + recipe.name + "_Albedo, _Normal, _AO, _StrandID and _Flow .png, and updates " + atlasPath +
                    ". UV sets are matched by strip name, so groups that selected them keep working. Existing texture import settings are kept.", MessageType.None);
            }
            else EditorGUILayout.HelpBox("Save this recipe as an asset to bake it.", MessageType.Warning);
            EditorGUILayout.PropertyField(output, new GUIContent("Output atlas"));
            serializedObject.ApplyModifiedProperties();
        }
    }
}
