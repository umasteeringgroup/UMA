#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

namespace UMA
{
    [CustomEditor(typeof(UMABlendShapeDynamicExpressions))]
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public sealed class UMABlendShapeDynamicExpressionsInspector : Editor
    {
        private UMABlendShapeExpressionPreset _sampleChoice;
        private bool _sampleChoiceSet;
        private string _filter = string.Empty;
        private readonly HashSet<string> _knownIds =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _knownIdList = new List<string>();
        private bool _knownIdsFromAvatar;
        private string _knownIdsSource = string.Empty;
        private double _knownIdsTime = -100.0;

        private static GUIContent _removeContent;
        private static GUIContent _menuContent;
        private static GUIContent _unknownContent;

        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            UMABlendShapeDynamicExpressions component =
                (UMABlendShapeDynamicExpressions)target;
            if (_removeContent == null)
            {
                _removeContent = new GUIContent("X", "Remove");
                _menuContent = new GUIContent("▾", "Pick an expression");
                _unknownContent = EditorGUIUtility.IconContent("console.warnicon.sml");
            }
            if (!_sampleChoiceSet)
            {
                _sampleChoice = component.preset;
                _sampleChoiceSet = true;
            }
            RefreshKnownIds(component);

            serializedObject.Update();
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));

            EditorGUILayout.HelpBox(
                "Adds empty blendshapes to the avatar's mesh and plays " +
                "DynamicExpressionPlayer expressions from their weights, so tools " +
                "that only drive blendshapes can animate the face. Each expression " +
                "maps weight 0..100 onto Min..Max.", MessageType.None);

            DrawProperty("expressionPlayer", "Expression Player");
            DrawProperty("targetRenderer", "Target Renderer");
            DrawProperty("source", "Source Lane");
            DrawProperty("releaseNeutralExpressions", "Release At Neutral");
            DrawProperty("updateMode", "Update Mode");
            DrawProperty("BlendShapesAdded", "Blend Shapes Added");
            DrawResolvedState(component);

            EditorGUILayout.Space();
            DrawSampleBox(component);

            EditorGUILayout.Space();
            DrawBlendShapeList(component);

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawProperty(string propertyName, string label)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property != null)
                EditorGUILayout.PropertyField(property, new GUIContent(label,
                    property.tooltip), true);
        }

        private void DrawResolvedState(UMABlendShapeDynamicExpressions component)
        {
            DynamicExpressionPlayer player = component.expressionPlayer != null
                ? component.expressionPlayer
                : component.GetComponentInParent<DynamicExpressionPlayer>();
            if (player == null)
            {
                EditorGUILayout.HelpBox("No DynamicExpressionPlayer on this " +
                    "object or a parent. Add one to the avatar, or assign " +
                    "Expression Player.", MessageType.Warning);
            }
            if (!Application.isPlaying) return;

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.ObjectField("Resolved Player",
                    component.ResolvedPlayer, typeof(DynamicExpressionPlayer), true);
                EditorGUILayout.ObjectField("Resolved Renderer",
                    component.ResolvedRenderer, typeof(SkinnedMeshRenderer), true);
            }
            if (component.UnresolvedExpressions.Count > 0)
            {
                EditorGUILayout.HelpBox("Expressions this avatar does not have " +
                    "(ignored): " + string.Join(", ", component.UnresolvedExpressions),
                    MessageType.Warning);
            }
            if (component.PreexistingBlendShapes.Count > 0)
            {
                EditorGUILayout.HelpBox("Already on the mesh, so not added (the " +
                    "real shape moves the mesh AND plays the expressions): " +
                    string.Join(", ", component.PreexistingBlendShapes),
                    MessageType.Info);
            }
        }

        private void DrawSampleBox(UMABlendShapeDynamicExpressions component)
        {
            EditorGUILayout.LabelField("Samples", EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Last Loaded",
                    UMABlendShapeExpressionPresets.GetDisplayName(component.preset));
                using (new EditorGUILayout.HorizontalScope())
                {
                    string[] names = new string[UMABlendShapeExpressionPresets.All.Length];
                    int selected = 0;
                    for (int i = 0; i < names.Length; i++)
                    {
                        names[i] = UMABlendShapeExpressionPresets.GetDisplayName(
                            UMABlendShapeExpressionPresets.All[i]);
                        if (UMABlendShapeExpressionPresets.All[i] == _sampleChoice)
                            selected = i;
                    }
                    selected = EditorGUILayout.Popup("Sample", selected, names);
                    _sampleChoice = UMABlendShapeExpressionPresets.All[selected];
                    if (GUILayout.Button("Load", GUILayout.Width(60f)))
                        LoadSample(component, _sampleChoice);
                }
                EditorGUILayout.LabelField(
                    UMABlendShapeExpressionPresets.GetDescription(_sampleChoice),
                    EditorStyles.wordWrappedMiniLabel);
            }
        }

        private void LoadSample(UMABlendShapeDynamicExpressions component,
            UMABlendShapeExpressionPreset sample)
        {
            int count = component.blendShapes != null ? component.blendShapes.Count : 0;
            if (count > 0 && !EditorUtility.DisplayDialog("Load Sample",
                "Replace the " + count + " blendshapes in the list with the " +
                UMABlendShapeExpressionPresets.GetDisplayName(sample) +
                " sample?", "Replace", "Cancel"))
                return;
            serializedObject.ApplyModifiedProperties();
            Undo.RecordObject(component, "Load Blendshape Expression Sample");
            component.LoadPreset(sample);
            EditorUtility.SetDirty(component);
            serializedObject.Update();
            GUIUtility.ExitGUI();
        }

        private void DrawBlendShapeList(UMABlendShapeDynamicExpressions component)
        {
            SerializedProperty list = serializedObject.FindProperty("blendShapes");
            EditorGUILayout.LabelField("Emulated Blendshapes (" + list.arraySize + ")",
                EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                _filter = EditorGUILayout.TextField("Filter", _filter);
                if (GUILayout.Button("Expand", EditorStyles.miniButtonLeft,
                    GUILayout.Width(56f)))
                    SetExpanded(list, true);
                if (GUILayout.Button("Collapse", EditorStyles.miniButtonRight,
                    GUILayout.Width(60f)))
                    SetExpanded(list, false);
            }
            if (!string.IsNullOrEmpty(_knownIdsSource))
                EditorGUILayout.LabelField("Expression ids from " + _knownIdsSource,
                    EditorStyles.miniLabel);

            int remove = -1;
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty element = list.GetArrayElementAtIndex(i);
                SerializedProperty nameProperty =
                    element.FindPropertyRelative("blendShapeName");
                SerializedProperty drivers =
                    element.FindPropertyRelative("expressions");
                if (!MatchesFilter(nameProperty, drivers)) continue;

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        Rect foldRect = GUILayoutUtility.GetRect(14f, 18f,
                            GUILayout.Width(14f));
                        element.isExpanded = EditorGUI.Foldout(foldRect,
                            element.isExpanded, GUIContent.none, true);
                        nameProperty.stringValue = EditorGUILayout.TextField(
                            nameProperty.stringValue);
                        EditorGUILayout.LabelField(drivers.arraySize == 1
                            ? "1 expr" : drivers.arraySize + " exprs",
                            EditorStyles.miniLabel, GUILayout.Width(50f));
                        if (GUILayout.Button(_removeContent, EditorStyles.miniButton,
                            GUILayout.Width(22f)))
                            remove = i;
                    }
                    if (Application.isPlaying)
                        DrawLiveWeight(component, i);
                    if (element.isExpanded)
                        DrawDrivers(drivers);
                }
            }
            if (remove >= 0)
                list.DeleteArrayElementAtIndex(remove);

            if (GUILayout.Button("Add Blendshape"))
            {
                int index = list.arraySize;
                list.InsertArrayElementAtIndex(index);
                SerializedProperty element = list.GetArrayElementAtIndex(index);
                element.FindPropertyRelative("blendShapeName").stringValue =
                    "New Blendshape " + (index + 1);
                SerializedProperty drivers = element.FindPropertyRelative("expressions");
                drivers.ClearArray();
                AddDriver(drivers);
                element.isExpanded = true;
                _filter = string.Empty;
            }
        }

        private void DrawLiveWeight(UMABlendShapeDynamicExpressions component,
            int listIndex)
        {
            SkinnedMeshRenderer renderer = component.ResolvedRenderer;
            int meshIndex = component.GetMeshBlendShapeIndex(listIndex);
            if (renderer == null || meshIndex < 0 || renderer.sharedMesh == null ||
                meshIndex >= renderer.sharedMesh.blendShapeCount)
            {
                EditorGUILayout.LabelField("Not on the mesh yet",
                    EditorStyles.miniLabel);
                return;
            }
            EditorGUI.BeginChangeCheck();
            float weight = EditorGUILayout.Slider("Weight (live)",
                renderer.GetBlendShapeWeight(meshIndex), 0f, 100f);
            if (EditorGUI.EndChangeCheck())
                renderer.SetBlendShapeWeight(meshIndex, weight);
        }

        private void DrawDrivers(SerializedProperty drivers)
        {
            int remove = -1;
            float oldLabelWidth = EditorGUIUtility.labelWidth;
            for (int d = 0; d < drivers.arraySize; d++)
            {
                SerializedProperty driver = drivers.GetArrayElementAtIndex(d);
                SerializedProperty expression = driver.FindPropertyRelative("expression");
                SerializedProperty min = driver.FindPropertyRelative("min");
                SerializedProperty max = driver.FindPropertyRelative("max");
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(16f);
                    bool unknown = _knownIdsFromAvatar &&
                        !string.IsNullOrWhiteSpace(expression.stringValue) &&
                        !_knownIds.Contains(expression.stringValue.Trim());
                    if (unknown)
                    {
                        GUIContent icon = new GUIContent(_unknownContent.image,
                            "Not an expression of this avatar's group.");
                        GUILayout.Label(icon, GUILayout.Width(18f), GUILayout.Height(18f));
                    }
                    expression.stringValue = EditorGUILayout.TextField(
                        expression.stringValue, GUILayout.MinWidth(80f));
                    if (GUILayout.Button(_menuContent, EditorStyles.miniButton,
                        GUILayout.Width(20f)))
                        ShowExpressionMenu(expression.propertyPath);
                    EditorGUIUtility.labelWidth = 28f;
                    min.floatValue = Mathf.Clamp01(EditorGUILayout.FloatField(
                        new GUIContent("Min", min.tooltip), min.floatValue,
                        GUILayout.Width(70f)));
                    max.floatValue = Mathf.Clamp01(EditorGUILayout.FloatField(
                        new GUIContent("Max", max.tooltip), max.floatValue,
                        GUILayout.Width(70f)));
                    EditorGUIUtility.labelWidth = oldLabelWidth;
                    if (GUILayout.Button("-", EditorStyles.miniButton,
                        GUILayout.Width(22f)))
                        remove = d;
                }
            }
            EditorGUIUtility.labelWidth = oldLabelWidth;
            if (remove >= 0) drivers.DeleteArrayElementAtIndex(remove);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(16f);
                if (GUILayout.Button("Add Expression", EditorStyles.miniButton,
                    GUILayout.Width(110f)))
                    AddDriver(drivers);
            }
        }

        private static void AddDriver(SerializedProperty drivers)
        {
            int index = drivers.arraySize;
            drivers.InsertArrayElementAtIndex(index);
            SerializedProperty driver = drivers.GetArrayElementAtIndex(index);
            driver.FindPropertyRelative("expression").stringValue = string.Empty;
            driver.FindPropertyRelative("min").floatValue = 0.5f;
            driver.FindPropertyRelative("max").floatValue = 1f;
        }

        private void ShowExpressionMenu(string propertyPath)
        {
            GenericMenu menu = new GenericMenu();
            SerializedObject so = serializedObject;
            for (int i = 0; i < _knownIdList.Count; i++)
            {
                string id = _knownIdList[i];
                menu.AddItem(new GUIContent(Category(id) + "/" + id), false, () =>
                {
                    so.Update();
                    SerializedProperty property = so.FindProperty(propertyPath);
                    if (property == null) return;
                    property.stringValue = id;
                    SerializedProperty driver = so.FindProperty(
                        propertyPath.Substring(0, propertyPath.LastIndexOf('.')));
                    // Visemes rest at 0; most other channels rest at 0.5.
                    if (driver != null && id.StartsWith("viseme_",
                        StringComparison.OrdinalIgnoreCase))
                        driver.FindPropertyRelative("min").floatValue = 0f;
                    so.ApplyModifiedProperties();
                });
            }
            if (_knownIdList.Count == 0)
                menu.AddDisabledItem(new GUIContent("No expressions found"));
            menu.ShowAsContext();
        }

        private static string Category(string id)
        {
            if (id.StartsWith("viseme_", StringComparison.OrdinalIgnoreCase))
                return "Visemes";
            if (id.EndsWith("Face", StringComparison.Ordinal))
                return "Emotions";
            if (id.IndexOf("Grasp", StringComparison.Ordinal) >= 0 ||
                id.IndexOf("Peace", StringComparison.Ordinal) >= 0 ||
                id.IndexOf("Rude", StringComparison.Ordinal) >= 0 ||
                id.IndexOf("Point", StringComparison.Ordinal) >= 0)
                return "Hands";
            if (id.StartsWith("head", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("neck", StringComparison.OrdinalIgnoreCase))
                return "Head and Neck";
            if (id.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Eyes";
            if (id.IndexOf("Brow", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Brows";
            return "Mouth and Face";
        }

        private bool MatchesFilter(SerializedProperty nameProperty,
            SerializedProperty drivers)
        {
            if (string.IsNullOrWhiteSpace(_filter)) return true;
            string filter = _filter.Trim();
            if (Contains(nameProperty.stringValue, filter)) return true;
            for (int d = 0; d < drivers.arraySize; d++)
                if (Contains(drivers.GetArrayElementAtIndex(d)
                    .FindPropertyRelative("expression").stringValue, filter))
                    return true;
            return false;
        }

        private static bool Contains(string value, string filter) =>
            !string.IsNullOrEmpty(value) &&
            value.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

        private static void SetExpanded(SerializedProperty list, bool expanded)
        {
            for (int i = 0; i < list.arraySize; i++)
                list.GetArrayElementAtIndex(i).isExpanded = expanded;
        }

        private void RefreshKnownIds(UMABlendShapeDynamicExpressions component)
        {
            if (EditorApplication.timeSinceStartup - _knownIdsTime < 1.0) return;
            _knownIdsTime = EditorApplication.timeSinceStartup;
            _knownIds.Clear();
            _knownIdList.Clear();
            _knownIdsFromAvatar = false;
            _knownIdsSource = string.Empty;

            DynamicExpressionPlayer player = component.ResolvedPlayer;
            if (player == null) player = component.expressionPlayer;
            if (player == null)
                player = component.GetComponentInParent<DynamicExpressionPlayer>();

            if (Application.isPlaying && player != null && player.ExpressionCount > 0)
            {
                AddIds(player.GetExpressionIds());
                _knownIdsSource = "the running player";
            }
            else
            {
                UMAExpressionGroup group = player != null
                    ? player.expressionGroupOverride : null;
                if (group == null)
                {
                    DynamicCharacterAvatar avatar =
                        component.GetComponentInParent<DynamicCharacterAvatar>();
                    RaceData race = null;
                    try
                    {
                        if (avatar != null && avatar.activeRace != null &&
                            !string.IsNullOrWhiteSpace(avatar.activeRace.name))
                            race = avatar.activeRace.data;
                    }
                    catch (Exception)
                    {
                        race = null;
                    }
                    if (race != null) group = race.expressionGroup;
                }
                if (group != null && group.expressions != null)
                {
                    for (int i = 0; i < group.expressions.Count; i++)
                        if (group.expressions[i] != null)
                            AddId(group.expressions[i].id);
                    _knownIdsSource = group.name;
                }
            }

            _knownIdsFromAvatar = _knownIdList.Count > 0;
            if (!_knownIdsFromAvatar)
            {
                AddIds(UMABlendShapeExpressionPresets.GetAllExpressionIds());
                _knownIdsSource = "the samples (no avatar group found)";
            }
        }

        private void AddIds(IList<string> ids)
        {
            for (int i = 0; i < ids.Count; i++) AddId(ids[i]);
        }

        private void AddId(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !_knownIds.Add(id)) return;
            _knownIdList.Add(id);
        }
    }
}
#endif
