using UnityEditor;
using UnityEngine;
using UMA;
using System;
using System.Collections.Generic;
using System.Reflection;
using UMA.Editors;
using UnityEngine.SceneManagement;
using UMA.CharacterSystem;
using System.Text;
using UMA.CharacterSystem.Editors;

namespace UMA
{

    [CustomEditor(typeof(DNA))]
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public class DNAEditor : Editor
    {
        private readonly UMAInspectorView inspectorView =
            new UMAInspectorView(typeof(DNA));
        SerializedProperty nameProp;
        SerializedProperty descriptionProp;
        SerializedProperty defaultValueProp;

        // For adding new DNAEffect
        private int selectedEffectTypeIndex = 0;
        private DNAEffect newEffectInstance = null;
        private Type[] effectTypes;
        private string[] effectTypeNames;
        private bool editorExpanded = true;
        private bool initialized = false;
        private bool showHelp = false;
        private const string PrefKey_AddNewExpanded = "UMA.DNAEditor.AddNewEffectExpanded";
        public DynamicCharacterAvatarEditor dcaContext = null;

        // Static, editor-only context bridge (weak reference to avoid leaks)
        private static WeakReference<DynamicCharacterAvatarEditor> _lastDcaCtx;

        private static DNAEffect CreateEffect(Type effectType, bool logFailure = true)
        {
            if (effectType == null || !typeof(DNAEffect).IsAssignableFrom(effectType) || effectType.IsAbstract || effectType.IsGenericType)
            {
                return null;
            }

            try
            {
                return Activator.CreateInstance(effectType) as DNAEffect;
            }
            catch (Exception e)
            {
                if (logFailure)
                {
                    Debug.LogError($"Unable to create DNA effect type '{effectType.FullName}': {e.Message}");
                }
                return null;
            }
        }

        public static void SetDcaContext(DynamicCharacterAvatarEditor editor)
        {
            if (editor == null) return;
            _lastDcaCtx = new WeakReference<DynamicCharacterAvatarEditor>(editor);
        }

        private void OnEnable()
        {
            nameProp = serializedObject.FindProperty("m_Name");
            descriptionProp = serializedObject.FindProperty("description");
            defaultValueProp = serializedObject.FindProperty("defaultValue");
            // Force re-initialization after domain reload — non-serialized fields
            // like effectTypes/effectNames are lost, and Initialize() running from
            // OnInspectorGUI may race with assembly loading.
            initialized = false;

            // Load persisted UI state
            editorExpanded = EditorPrefs.GetBool(PrefKey_AddNewExpanded, true);

            // Attempt to capture the calling DCA editor if provided
            if (dcaContext == null && _lastDcaCtx != null && _lastDcaCtx.TryGetTarget(out var ctx) && ctx != null)
            {
                dcaContext = ctx;
            }

            // Eagerly populate effect types so they're ready before the first repaint
            Initialize();
        }

        private void OnDisable()
        {
            // Save UI state
            EditorPrefs.SetBool(PrefKey_AddNewExpanded, editorExpanded);
            dcaContext = null;
        }

        void Initialize()
        {
            if (initialized) return;

            // Find all non-abstract, non-generic subclasses of DNAEffect
            var baseType = typeof(DNAEffect);
            var assemblies = global::UMA.UMAUnityCompat.GetLoadedAssemblies();
            var typesList = new List<Type>();
            var namesList = new List<string>();
            foreach (var asm in assemblies)
            {
                Type[] types;
                try { types = asm.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                catch { continue; }
                if (types == null) continue;
                foreach (var t in types)
                {
                    if (t == null) continue;
                    if (baseType.IsAssignableFrom(t) && CreateEffect(t, false) != null)
                    {
                        typesList.Add(t);
                        namesList.Add(t.Name);
                    }
                }
            }
            effectTypes = typesList.ToArray();
            effectTypeNames = namesList.ToArray();

            // Only mark initialized if we actually found types; otherwise leave
            // initialized=false so the next call (e.g., after assembly reload
            // completes) retries the reflection scan.
            initialized = (effectTypes.Length > 0);
        }

        public override void OnInspectorGUI()
        {
            Initialize();
            DNA targetDNA = target as DNA;

            serializedObject.Update();
            Undo.RecordObject(target, "Edit DNA");
            bool advanced = inspectorView.DrawSelector();
            if (advanced)
            using (inspectorView.Section("Asset utilities",
                "Ping locates this DNA asset in the Project window. Save Now flushes pending asset changes. Rebuild Characters regenerates every editor UMA and can be expensive in large scenes."))
            {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Ping DNA Asset", GUILayout.Width(150)))
            {
                EditorGUIUtility.PingObject(target);
            }
            if (GUILayout.Button("Save Now", GUILayout.Width(100)))
            {
                EditorUtility.SetDirty(target);
                AssetDatabase.SaveAssetIfDirty(target);
            }
            if (GUILayout.Button("Rebuild Characters", GUILayout.Width(150)))
            {
                UMAAssetIndexer.RebuildAllUMAS();
            }
            GUILayout.EndHorizontal();
            }

            using (inspectorView.Section("DNA definition",
                "Display Name and Description explain the control to artists. Default Value is the neutral normalized value used when no source drives this DNA. Asset Name is shown in Advanced View because renaming can affect external workflows."))
            {
                if (advanced && nameProp != null)
                    EditorGUILayout.PropertyField(nameProp,
                        new GUIContent("Asset Name"));
                EditorGUILayout.PropertyField(descriptionProp,
                    new GUIContent("Description"));
                EditorGUILayout.PropertyField(defaultValueProp,
                    new GUIContent("Default Value"));
                SerializedProperty display = serializedObject.FindProperty(
                    "displayName");
                if (display != null)
                    EditorGUILayout.PropertyField(display,
                        new GUIContent("Display Name"));
            }


            // Foldout for Add New Effect with persistence
            if (advanced)
            using (inspectorView.Section("Add or copy effects",
                "Choose an effect type and configure its mapping before adding it. Bone effects can select a transform from the current avatar context. The drop area copies effects from another DNA asset without linking the two assets."))
            {
            bool prevExpanded = editorExpanded;
            editorExpanded = GUIHelper.FoldoutBar(editorExpanded, "Add New Effect Settings");
            if (editorExpanded != prevExpanded)
            {
                EditorPrefs.SetBool(PrefKey_AddNewExpanded, editorExpanded);
            }
            if (editorExpanded)
            {
                ShowAddNew(targetDNA);
            }
            }

            // Draw existing effects
            using (inspectorView.Section("Effects and joint ownership",
                "Effects run from top to bottom. Enabled controls participation; the mapping curve converts this DNA's normalized value into the effect value. Bone effects declare the actual rig transforms they own. Build-requiring mesh or texture effects are suitable for occasional customization but should not be continuously animated."))
            {
            GUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Existing Effects", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            showHelp = GUILayout.Toggle(showHelp, "Show Help", "Button", GUILayout.Width(100));
            GUILayout.EndHorizontal();
            if (advanced) GUILayout.BeginHorizontal();
            if (advanced)
            {
            if (GUILayout.Button("Select All", GUILayout.Width(80)))
            {
                foreach (var effect in targetDNA.effects)
                {
                    effect.selected = true;
                }
            }
            if (GUILayout.Button("Deselect All", GUILayout.Width(100)))
            {
                foreach (var effect in targetDNA.effects)
                {
                    effect.selected = false;
                }
            }
            if (GUILayout.Button("Remove Selected", GUILayout.Width(130)))
            {
                targetDNA.effects.RemoveAll(e => e.selected);
                EditorUtility.SetDirty(targetDNA);
                serializedObject.Update();
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Expand All", GUILayout.Width(100)))
            {
                foreach (var effect in targetDNA.effects)
                {
                    effect.expanded = true;
                }
            }
            if (GUILayout.Button("Collapse All", GUILayout.Width(100)))
            {
                foreach (var effect in targetDNA.effects)
                {
                    effect.expanded = false;
                }
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Disable all"))
            {
                foreach (var effect in targetDNA.effects)
                {
                    effect.enabled = false;
                }
                EditorUtility.SetDirty(targetDNA);
            }
            if (GUILayout.Button("Enable all"))
            {
                foreach (var effect in targetDNA.effects)
                {
                    effect.enabled = true;
                }
                EditorUtility.SetDirty(targetDNA);
            }
            GUILayout.EndHorizontal();
            }
            int deleteme = -1;
            for (int i = 0; i < targetDNA.effects.Count; i++)
            {
                deleteme = ShowEffect(targetDNA, deleteme, i);
            }
            if (deleteme >= 0)
            {
                targetDNA.effects.RemoveAt(deleteme);
                EditorUtility.SetDirty(targetDNA);
                serializedObject.Update();
            }
            }

            using (inspectorView.Section("Performance and validation",
                "Runtime-only effects can update every frame without rebuilding the avatar. Build effects request mesh, texture or shared-color generation and are debounced by Dynamic Expression Player. Null effects and unnamed bone or shader targets should be corrected before shipping."))
                DrawDNAValidation(targetDNA);


            serializedObject.ApplyModifiedProperties();
        }

        private static void DrawDNAValidation(DNA dna)
        {
            int runtimeEffects = 0;
            int buildEffects = 0;
            int disabled = 0;
            int missing = 0;
            ExpressionEffectPhase phases = ExpressionEffectPhase.None;
            if (dna.effects != null)
                for (int i = 0; i < dna.effects.Count; i++)
                {
                    DNAEffect effect = dna.effects[i];
                    if (effect == null) { missing++; continue; }
                    if (!effect.enabled) { disabled++; continue; }
                    phases |= effect.ExpressionPhases;
                    if (effect.RequiresExpressionBuild) buildEffects++;
                    else runtimeEffects++;
                }
            EditorGUILayout.LabelField("Runtime-only effects",
                runtimeEffects.ToString());
            EditorGUILayout.LabelField("Build-requesting effects",
                buildEffects.ToString());
            EditorGUILayout.LabelField("Active phases", phases.ToString());
            if (disabled > 0)
                EditorGUILayout.HelpBox(disabled + " effect(s) are disabled.",
                    MessageType.Info);
            if (missing > 0)
                EditorGUILayout.HelpBox(missing + " effect entries are missing.",
                    MessageType.Error);
            if (buildEffects > 0)
                EditorGUILayout.HelpBox(
                    "This DNA can request avatar builds. Avoid driving it every frame unless rebuild behavior is intentional.",
                    MessageType.Warning);
            DrawSkippedAtDefaultWarnings(dna);
        }

        /// <summary>
        /// An effect that runs while the recipe is loaded is skipped while its DNA is at the default value,
        /// unless it says it applies there. If its mapping gives a value at the default, the character
        /// shows nothing at the default and jumps as soon as the slider leaves it.
        /// </summary>
        private static void DrawSkippedAtDefaultWarnings(DNA dna)
        {
            if (dna.effects == null) return;
            for (int i = 0; i < dna.effects.Count; i++)
            {
                DNAEffect effect = dna.effects[i];
                if (!IsSkippedAtDefaultWithAValue(dna, effect, out float mapped)) continue;
                string label = string.IsNullOrEmpty(effect.EffectName)
                    ? effect.GetType().Name : effect.EffectName;
                EditorGUILayout.HelpBox(
                    "'" + label + "' gives " + mapped.ToString("0.###") +
                    " at this DNA's default value (" + dna.defaultValue.ToString("0.###") +
                    "), but this kind of effect is skipped at the default. The character will show nothing at the default and jump when the slider leaves it. Use a default value, curve or Min/Max that gives 0 at the default.",
                    MessageType.Warning);
            }
        }

        public static bool IsSkippedAtDefaultWithAValue(DNA dna, DNAEffect effect, out float mapped)
        {
            mapped = 0f;
            if (dna == null || effect == null || !effect.enabled || effect.AppliesAtDefaultValue ||
                (effect.ExpressionPhases & ExpressionEffectPhase.BuildAfterRecipe) == 0)
                return false;
            mapped = effect.GetMappedValue(dna.defaultValue);
            return Mathf.Abs(mapped) > 0.0001f;
        }

        private int ShowEffect(DNA targetDNA, int deleteme, int i)
        {
            EditorGUI.BeginChangeCheck();
            var effect = targetDNA.effects[i];
            if (effect == null)
            {
                // draw "effect is null" message. Give option to remove it
                EditorGUILayout.BeginVertical("box");
                EditorGUILayout.LabelField($"Effect at index {i} is null. Remove it?", EditorStyles.boldLabel);
                if (GUILayout.Button("Remove"))
                {
                    deleteme = i;
                }
                EditorGUILayout.EndVertical();
                return deleteme;
            }
            bool deletemeFlag = false;
            bool selected = effect.selected;
            string effectTitle = effect.title + (effect.enabled == false ? " (Disabled)" : "");

            effect.expanded = GUIHelper.FoldoutBarWithDeleteAndSelect(effect.expanded, effectTitle, ref selected, out deletemeFlag);
            effect.selected = selected;

            if (deletemeFlag)
            {
                deleteme = i; // Mark this index for deletion
                return deleteme;
            }
            // Draw the effect's GUI
            if (effect.expanded)
            {
                // Effects are edited directly, not through the SerializedObject, so the asset must be marked
                // dirty here or the change (a curve, a mapping value, a name) stays in memory and is never saved.
                // Folding and selecting above are left out: they only change how the inspector looks.
                EditorGUI.BeginChangeCheck();
                GUIHelper.BeginVerticalPadded(3, new Color(0.75f, 0.875f, 1f, 0.3f));
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"{effect.GetType().Name}: {effect.EffectName}", EditorStyles.boldLabel);
                if (GUILayout.Button("Duplicate", GUILayout.Width(100)))
                {
                    // Deep clone the effect and add it
                    var clone = CloneDNAEffect(effect);
                    (target as DNA).effects.Add(clone);
                    EditorUtility.SetDirty(target);
                    AssetDatabase.SaveAssetIfDirty(target);
                    BuildCharacterIfPossible();
                }
                if (GUILayout.Button("Remove", GUILayout.Width(60)))
                {
                    deleteme = i; // Mark this index for deletion
                }
                EditorGUILayout.EndHorizontal();
                effect.enabled = EditorGUILayout.Toggle("Enabled", effect.enabled);
                // Custom drawing for bone effects to add bone picker next to text field
                if (!DrawBoneEffectGUIWithPicker(effect, targetDNA, showHelp))
                {
                    // Fallback to default GUI
                    effect.DoGui(true, showHelp, out AnimationCurve curveToCopy);
                    CopyCurveToSelected(effect, targetDNA, curveToCopy);
                }

                // Extra utility button for bone-based effects
                DrawSelectBoneButtonIfApplicable(effect);

                GUIHelper.EndVerticalPadded();
                if (EditorGUI.EndChangeCheck())
                {
                    EditorUtility.SetDirty(targetDNA);
                }
            }
            if (EditorGUI.EndChangeCheck())
            {
                BuildCharacterIfPossible();
            }
            return deleteme;
        }

        private void CopyCurveToSelected(DNAEffect effect, DNA targetDNA, AnimationCurve curveToCopy)
        {
            if (curveToCopy != null)
            {
                // Copy curve data to all effects that are selected
                foreach (var e in targetDNA.effects)
                {
                    if (e != effect && e != null)
                    {
                        if (e.selected)
                        {
                            // Each effect gets its own copy; a shared curve would make editing one change the others.
                            e.curve = new AnimationCurve(curveToCopy.keys)
                            {
                                preWrapMode = curveToCopy.preWrapMode,
                                postWrapMode = curveToCopy.postWrapMode
                            };
                        }
                    }
                }
                EditorUtility.SetDirty(target);
                AssetDatabase.SaveAssetIfDirty(target);
                BuildCharacterIfPossible();
            }
        }

        private void BuildCharacterIfPossible()
        {
            // If we have a DCA context, trigger a rebuild
            if (dcaContext != null)
            {
                dcaContext.GenerateSingleUMA();
            }
        }

        private void ShowAddNew(DNA targetDNA)
        {
            GUIHelper.BeginVerticalPadded(3, new Color(0.75f, 0.875f, 1f, 0.3f));
            EditorGUILayout.LabelField("Add the New Effect", EditorStyles.boldLabel);

            if (!initialized)
            {
                Initialize();
            }

            if (effectTypes != null && effectTypes.Length > 0)
            {
                selectedEffectTypeIndex = EditorGUILayout.Popup("Effect Type", selectedEffectTypeIndex, effectTypeNames);

                // Create a new instance if needed or if type changed
                Type selectedType = effectTypes[selectedEffectTypeIndex];
                if (newEffectInstance == null || newEffectInstance.GetType() != selectedType)
                {
                    newEffectInstance = CreateEffect(selectedType);
                }

                // Draw fields for the new effect instance
                if (newEffectInstance != null)
                {
                    // If it's a bone effect, draw using our picker-enabled GUI to match inspector behavior
                    if (!DrawBoneEffectGUIWithPicker(newEffectInstance, target as DNA, showHelp))
                    {
                        newEffectInstance.DoGui(true, showHelp, out AnimationCurve curveToCopy);
                        if (curveToCopy != null)
                        {
                            CopyCurveToSelected(null, targetDNA, curveToCopy);
                        }
                    }

                    DrawCopyEffectsDropPad(targetDNA);

                    if (GUILayout.Button("Add Effect"))
                    {
                        // Deep clone to avoid sharing the temp instance
                        var clone = CloneDNAEffect(newEffectInstance);
                        if (clone != null)
                        {
                            (target as DNA).effects.Add(clone);
                            newEffectInstance = CreateEffect(selectedType); // reset for next add
                            EditorUtility.SetDirty(target);
                            AssetDatabase.SaveAssetIfDirty(target);
                            BuildCharacterIfPossible();
                        }
                    }
                }
            }
            else
            {
                EditorGUILayout.HelpBox("No DNAEffect types found.", MessageType.Warning);
            }
            GUIHelper.EndVerticalPadded();
        }

        // Helper to deep clone a DNAEffect (since Unity doesn't serialize managedReferenceValue directly from a temp object)
        private DNAEffect CloneDNAEffect(DNAEffect effect)
        {
            var type = effect.GetType();
            var clone = CreateEffect(type);
            if (clone == null)
            {
                return null;
            }
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (field.IsNotSerialized) continue;
                if (field.Name.ToLower() == "curve") 
                {
                    var originalCurve = field.GetValue(effect) as AnimationCurve;
                    if (originalCurve != null)
                    {
                        var curveCopy = new AnimationCurve(originalCurve.keys);
                        field.SetValue(clone, curveCopy);
                    }
                }
                else
                {
                    field.SetValue(clone, field.GetValue(effect));
                }
                //field.SetValue(clone, field.GetValue(effect));
            }
            return clone;
        }

        // Draws the bone selection button for applicable DNAEffects
        private void DrawSelectBoneButtonIfApplicable(DNAEffect effect)
        {
            string boneName = null;
            if (effect is DNAEffect_BoneTranslate bt)
            {
                boneName = bt.BoneName;
            }
            else if (effect is DNAEffect_BoneRotate br)
            {
                boneName = br.BoneName;
            }
            else if (effect is DNAEffect_BoneScale bs)
            {
                boneName = bs.BoneName;
            }
            else if (effect is DNAEffect_BoneTransform btf)
            {
                boneName = btf.boneName;
            }

            if (boneName == null)
            {
                return; // not a bone effect
            }

            EditorGUILayout.Space();
            EditorGUILayout.BeginHorizontal();
            GUI.enabled = !string.IsNullOrEmpty(boneName);
            if (GUILayout.Button("Select Bone in Hierarchy"))
            {
                SelectBoneInSelectedDCA(boneName);
            }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();
        }

        private static void SelectBoneInSelectedDCA(string boneName)
        {
            if (string.IsNullOrEmpty(boneName)) return;
            var active = Selection.activeGameObject;
            if (active == null) return; // nothing selected

            var dca = active.GetComponent<DynamicCharacterAvatar>();
            if (dca == null) return; // do nothing if no DCA on the selection

            GameObject boneGO = null;
            try
            {
                // Prefer UMA skeleton lookup if available
                boneGO = dca.GetBoneGameObject(boneName);
            }
            catch { }

            if (boneGO == null)
            {
                // Fallback: search by name in hierarchy (include inactive)
                var t = FindChildRecursive(active.transform, boneName);
                if (t != null) boneGO = t.gameObject;
            }

            if (boneGO != null)
            {
                Selection.activeGameObject = boneGO;
                EditorGUIUtility.PingObject(boneGO);
                if (SceneView.lastActiveSceneView != null)
                {
                    SceneView.lastActiveSceneView.FrameSelected();
                }
            }
            // else: silently do nothing
        }

        private static Transform FindChildRecursive(Transform parent, string name)
        {
            if (parent == null) return null;
            // breadth-first search
            var queue = new Queue<Transform>();
            queue.Enqueue(parent);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (current.name == name) return current;
                for (int i = 0; i < current.childCount; i++)
                {
                    queue.Enqueue(current.GetChild(i));
                }
            }
            return null;
        }

        /// <summary>
        /// Finds the first DynamicCharacterAvatar in any open scene. Returns null if none found.
        /// </summary>
        private static DynamicCharacterAvatar FindFirstSceneDCA()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                var roots = scene.GetRootGameObjects();
                for (int j = 0; j < roots.Length; j++)
                {
                    var dca = roots[j].GetComponentInChildren<DynamicCharacterAvatar>(true);
                    if (dca != null) return dca;
                }
            }
            return null;
        }

        // Returns true if handled with custom drawer
        private bool DrawBoneEffectGUIWithPicker(DNAEffect effect, DNA owner, bool showHelp)
        {
            // Resolve DCA: prefer active selection, fall back to first scene DCA
            var activeGO = Selection.activeGameObject;
            var dca = (activeGO != null) ? activeGO.GetComponent<DynamicCharacterAvatar>() : null;
            if (dca == null)
            {
                dca = FindFirstSceneDCA();
            }

            if (effect is DNAEffect_BoneTranslate e1)
            {
                DrawBoneFieldWithMenu(() => e1.BoneName, v => e1.BoneName = v, dca, owner, "Bone Name", effect);
                e1.Translation = EditorGUILayout.Vector3Field("Translation", e1.Translation);
                // Draw common controls from base
                DrawEffectCommon(effect, showHelp);
                return true;
            }
            if (effect is DNAEffect_BoneRotate e2)
            {
                DrawBoneFieldWithMenu(() => e2.BoneName, v => e2.BoneName = v, dca, owner, "Bone Name", effect);
                e2.RotationAxis = EditorGUILayout.Vector3Field("Rotation Axis", e2.RotationAxis);
                e2.RotationAngle = EditorGUILayout.FloatField("Rotation Angle (degrees)", e2.RotationAngle);
                DrawEffectCommon(e2, showHelp);
                return true;
            }
            if (effect is DNAEffect_BoneScale e3)
            {
                DrawBoneFieldWithMenu(() => e3.BoneName, v => e3.BoneName = v, dca, owner, "Bone Name", effect);
                GUILayout.BeginHorizontal();
                e3.ScaleFactor = EditorGUILayout.Vector3Field("Scale Factor", e3.ScaleFactor);
                if (GUILayout.Button("Uniform", GUILayout.MaxWidth(80)))
                {
                    float uniform = EditorGUILayout.FloatField("Uniform Scale", e3.ScaleFactor.x);
                    e3.ScaleFactor = new Vector3(uniform, uniform, uniform);
                }
                if (GUILayout.Button("Copy to Selected", GUILayout.MaxWidth(120)))
                {
                    foreach (var otherEffect in (owner as DNA).effects)
                    {
                        if (otherEffect != effect && otherEffect is DNAEffect_BoneScale otherScaleEffect)
                        {
                            if (otherScaleEffect.selected)
                            {
                                otherScaleEffect.ScaleFactor = e3.ScaleFactor;
                            }
                        }
                    }
                    EditorUtility.SetDirty(owner);
                    AssetDatabase.SaveAssetIfDirty(owner);
                    BuildCharacterIfPossible();
                }
                GUILayout.EndHorizontal();
                DrawEffectCommon(effect, showHelp);
                return true;
            }
            if (effect is DNAEffect_BoneTransform e4)
            {
                DrawBoneFieldWithMenu(() => e4.boneName, v => e4.boneName = v, dca, owner, "Bone Name", effect);
                e4.Position = EditorGUILayout.Vector3Field("Position Offset", e4.Position);
                e4.Rotation = EditorGUILayout.Vector3Field("Rotation Offset", e4.Rotation);
                e4.Scale = EditorGUILayout.Vector3Field("Scale Multiplier", e4.Scale);
                DrawEffectCommon(effect, showHelp);
                return true;
            }
            return false;
        }

        private void DrawEffectCommon(DNAEffect effect, bool showHelp)
        {
            // Replicate the common fields from DNAEffect.DoGui
            effect.EffectName = EditorGUILayout.DelayedTextField("Effect Name", effect.EffectName);
            GUILayout.BeginHorizontal();
            effect.DrawCurveField();
            if (effect.curve != null)
            {
                if (GUILayout.Button("Reset", GUILayout.MaxWidth(50)))
                {
                    // A null curve is saved as a curve with no keys. Store the straight line itself.
                    effect.curve = AnimationCurve.Linear(0, 0, 1, 1);
                }
                if (GUILayout.Button("Zero", GUILayout.MaxWidth(50)))
                {
                    effect.curve = new AnimationCurve(new Keyframe(0, 0), new Keyframe(1, 0));
                }
                if (GUILayout.Button("Copy to Selected", GUILayout.MaxWidth(120)))
                {
                    // Copy this curve to all selected effects
                    // Fix: Use owner reference instead of missing targetDNA
                    CopyCurveToSelected(effect, target as DNA, effect.curve);
                }
            }
            else
            {
                if (GUILayout.Button("Set Linear", GUILayout.MaxWidth(100)))
                {
                    effect.curve = new AnimationCurve(new Keyframe(0, 0), new Keyframe(1, 1));
                }
            }
            GUILayout.EndHorizontal();
            if (showHelp)
            {
                EditorGUILayout.HelpBox(effect.Description, MessageType.Info);
            }
            effect.minMapping = EditorGUILayout.DelayedFloatField("Min", effect.minMapping);
            effect.maxMapping = EditorGUILayout.DelayedFloatField("Max", effect.maxMapping);
            EditorGUILayout.HelpBox("You can load a template curve here. This will set the Min, Max and Curve values to the values in the template curve. The template curve is not saved.", MessageType.Info);
            var curveAsset = (DNACurve)EditorGUILayout.ObjectField("Template Curve", null, typeof(DNACurve), false);
            if (curveAsset != null)
            {
                effect.minMapping = curveAsset.minMapping;
                effect.maxMapping = curveAsset.maxMapping;
                effect.curve = curveAsset.Curve;
            }
        }

        private void DrawCopyEffectsDropPad(DNA owner)
        {
            Rect dropArea = GUILayoutUtility.GetRect(0f, 42f, GUILayout.ExpandWidth(true));
            GUI.Box(dropArea, "Drop DNA here to copy the effects to this DNA");

            Event evt = Event.current;
            if (!dropArea.Contains(evt.mousePosition))
            {
                return;
            }

            if (evt.type == EventType.DragUpdated)
            {
                bool validDrop = false;
                for (int i = 0; i < DragAndDrop.objectReferences.Length; i++)
                {
                    DNA droppedDNA = DragAndDrop.objectReferences[i] as DNA;
                    if (droppedDNA != null && droppedDNA != owner)
                    {
                        validDrop = true;
                        break;
                    }
                }

                DragAndDrop.visualMode = validDrop ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
                evt.Use();
                return;
            }

            if (evt.type == EventType.DragPerform)
            {
                DNA sourceDNA = null;
                for (int i = 0; i < DragAndDrop.objectReferences.Length; i++)
                {
                    DNA droppedDNA = DragAndDrop.objectReferences[i] as DNA;
                    if (droppedDNA != null && droppedDNA != owner)
                    {
                        sourceDNA = droppedDNA;
                        break;
                    }
                }

                if (sourceDNA == null)
                {
                    evt.Use();
                    return;
                }

                DragAndDrop.AcceptDrag();
                Undo.RecordObject(owner, "Copy DNA Effects");
                owner.effects.Clear();
                if (sourceDNA.effects != null)
                {
                    for (int i = 0; i < sourceDNA.effects.Count; i++)
                    {
                        DNAEffect effect = sourceDNA.effects[i];
                        if (effect != null)
                        {
                            owner.effects.Add(CloneDNAEffect(effect));
                        }
                    }
                }

                EditorUtility.SetDirty(owner);
                AssetDatabase.SaveAssetIfDirty(owner);
                serializedObject.Update();
                BuildCharacterIfPossible();
                Repaint();
                evt.Use();
            }
        }

        private void DrawBoneFieldWithMenu(Func<string> getBone, Action<string> setBone, DynamicCharacterAvatar dca, DNA owner, string label, DNAEffect effect)
        {
            EditorGUILayout.BeginHorizontal();
            string current = getBone();
            string edited = EditorGUILayout.DelayedTextField(label, current);
            if (!string.Equals(edited, current, StringComparison.Ordinal))
            {
                Undo.RecordObject(owner, "Set Bone Name");
                setBone(edited);
                EditorUtility.SetDirty(owner);
                BuildCharacterIfPossible();
            }

            if (GUILayout.Button("Pick Bone...", GUILayout.Width(90)))
            {
                if (dca == null)
                    dca = FindFirstSceneDCA();

                string filter = getBone();
                ShowBonePickerMenu(dca, filter, (picked) =>
                {
                    Undo.RecordObject(owner, "Set Bone Name");
                    setBone(picked);
                    if (string.IsNullOrEmpty(effect.EffectName))
                    {
                        effect.EffectName = $"{effect.baseEffectName}: {picked}";
                    }
                    EditorUtility.SetDirty(owner);
                    Repaint();
                });
            }
            EditorGUILayout.EndHorizontal();
            if (dca == null)
            {
                EditorGUILayout.HelpBox("No DynamicCharacterAvatar found in selection or scene. Type a bone name manually, or place a DCA in the scene to enable the bone picker.", MessageType.Info);
            }
        }

        private void ShowBonePickerMenu(DynamicCharacterAvatar dca, string filter, Action<string> onPicked)
        {
            var menu = new GenericMenu();

            if (dca == null)
            {
                menu.AddDisabledItem(new GUIContent("No DCA in selection or scene"));
                menu.AddDisabledItem(new GUIContent("Place a DynamicCharacterAvatar in the scene first"));
                menu.ShowAsContext();
                return;
            }

            var names = CollectBoneNames(dca);

            // Filter names by the search string (case-insensitive contains)
            if (!string.IsNullOrEmpty(filter))
            {
                var filtered = new List<string>(names.Count);
                for (int i = 0; i < names.Count; i++)
                {
                    if (names[i].IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                        filtered.Add(names[i]);
                }
                names = filtered;
            }

            if (names.Count == 0)
            {
                menu.AddDisabledItem(new GUIContent(string.IsNullOrEmpty(filter)
                    ? "No bones found on this DCA"
                    : $"No bones matching \"{filter}\""));
            }
            else
            {
                // Group by first camel word
                foreach (var name in names)
                {
                    if (string.IsNullOrEmpty(name)) continue;
                    string first;
                    string rest;
                    SplitCamelFirstAndRest(name, out first, out rest);
                    if (string.IsNullOrEmpty(first)) first = name;
                    if (string.IsNullOrEmpty(rest)) rest = name;
                    var content = new GUIContent(first + "/" + rest);
                    menu.AddItem(content, false, (obj) =>
                    {
                        onPicked?.Invoke((string)obj);
                    }, name);
                }
            }
            menu.ShowAsContext();
        }

        private List<string> CollectBoneNames(DynamicCharacterAvatar dca)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                var skeleton = dca != null ? dca.skeleton : null;
                if (skeleton != null)
                {
                    var pairs = skeleton.GetBoneHashNames();
                    if (pairs != null)
                    {
                        for (int i = 0; i < pairs.Count; i++)
                        {
                            var name = pairs[i].Value;
                            if (!string.IsNullOrEmpty(name)) set.Add(name);
                        }
                    }
                }
            }
            catch { }

            if (set.Count == 0 && dca != null)
            {
                // Fallback: traverse hierarchy
                var trs = dca.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < trs.Length; i++)
                {
                    var n = trs[i].name;
                    if (!string.IsNullOrEmpty(n)) set.Add(n);
                }
            }
            var list = new List<string>(set.Count);
            foreach (string entry in set)
            {
                list.Add(entry);
            }
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        private static void SplitCamelFirstAndRest(string src, out string first, out string rest)
        {
            first = string.Empty;
            rest = string.Empty;
            if (string.IsNullOrEmpty(src)) return;
            var parts = new List<string>();
            var sb = new StringBuilder();
            for (int i = 0; i < src.Length; i++)
            {
                char c = src[i];
                if (i > 0 && char.IsUpper(c))
                {
                    if (sb.Length > 0)
                    {
                        parts.Add(sb.ToString());
                        sb.Length = 0;
                    }
                }
                sb.Append(c);
            }
            if (sb.Length > 0) parts.Add(sb.ToString());
            if (parts.Count == 0)
            {
                first = src;
                rest = src;
                return;
            }
            first = parts[0];
            if (parts.Count > 1)
            {
                var restBuilder = new StringBuilder();
                for (int partIndex = 1; partIndex < parts.Count; partIndex++)
                {
                    restBuilder.Append(parts[partIndex]);
                }
                rest = restBuilder.ToString();
            }
            else
            {
                rest = src; // single-part names still select the full name
            }
        }
    }
}
