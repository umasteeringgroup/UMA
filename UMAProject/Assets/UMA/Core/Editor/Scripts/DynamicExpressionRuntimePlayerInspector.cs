#if UNITY_EDITOR
using System.Collections.Generic;
using UMA;
using UMA.Editors;
using UnityEditor;
using UnityEngine;

namespace UMA
{

    [CustomEditor(typeof(DynamicExpressionPlayer))]
    public sealed class DynamicExpressionRuntimePlayerInspector : Editor
    {
        private readonly UMAInspectorView inspectorView =
            new UMAInspectorView(typeof(DynamicExpressionPlayer));
        private bool _showDiagnostics = true;
        private bool _showPreview = true;

        private const ExpressionEffectPhase BuildPhases =
            ExpressionEffectPhase.BuildAfterRecipe |
            ExpressionEffectPhase.BuildPreApply |
            ExpressionEffectPhase.BuildApply |
            ExpressionEffectPhase.BuildPostApply;

        private static readonly GUIContent AddRandomEntryContent =
            new GUIContent("Add Random Expression",
                "Adds an entry: one or more expressions that play together.");
        private static readonly GUIContent AddRandomChannelContent =
            new GUIContent("Add Expression",
                "Adds an expression to this entry. All expressions in an entry ease in and out together.");
        private static readonly GUIContent PlayRandomContent =
            new GUIContent("Play",
                "Plays this entry now. Available in Play mode.");
        private static readonly GUIContent RemoveRandomEntryContent =
            new GUIContent("Remove", "Removes this entry.");
        private static readonly GUIContent RemoveRandomChannelContent =
            new GUIContent("-", "Removes this expression from the entry.");

        public override bool RequiresConstantRepaint() =>
            Application.isPlaying &&
            ((DynamicExpressionPlayer)target).ActiveRandomExpressionIndex >= 0;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            using (inspectorView.Section("Expression setup",
                "Expression Group Override replaces the active race's expression group for this player. When it is empty, the race group is used. Legacy Inline Expressions are only used when no group can be resolved; keep them for older content, but use an Expression Group for new compound DNA, blendshape, material, and bone effects."))
            {
                inspectorView.Field(serializedObject, "expressionGroupOverride", "Expression Group Override");
                inspectorView.Field(serializedObject, "Expressions", "Legacy Inline Expressions");
            }

            using (inspectorView.Section("Rig ownership",
                "Mecanim Override options let the expression player control the listed joint families after animation. Disable an override when the Animator or another runtime system must retain ownership. Generic Bone Joints classifies bones on Generic or non-humanoid rigs so expression effects can restore and apply them correctly."))
            {
                inspectorView.Field(serializedObject, "overrideMecanimEyes", "Override Mecanim Eyes");
                inspectorView.Field(serializedObject, "overrideMecanimJaw", "Override Mecanim Jaw");
                inspectorView.Field(serializedObject, "overrideMecanimNeck", "Override Mecanim Neck");
                inspectorView.Field(serializedObject, "overrideMecanimHead", "Override Mecanim Head");
                inspectorView.Field(serializedObject, "overrideMecanimHands", "Override Mecanim Hands");
                inspectorView.Field(serializedObject, "genericBoneJoints", "Generic Bone Joints");
            }

            using (inspectorView.Section("Natural head motion",
                "Natural Head Motion is active only while Override Mecanim Head is enabled. Idle Degrees adds restrained background movement. Speech Degrees adds small nods timed from active Viseme roles and their transitions. Expression Degrees adds slower movement from emotion and custom channels. Frequency controls the idle/expressive pace, and Ease Time prevents starts and stops from snapping. Authored head expressions and Animator look-at automatically reduce this procedural layer so intentional performances remain in control."))
            {
                SerializedProperty headOverride = inspectorView.Property(
                    serializedObject, "overrideMecanimHead");
                inspectorView.Field(serializedObject,
                    "EnableNaturalHeadMotion", "Enable Natural Head Motion");
                SerializedProperty enabled = inspectorView.Property(
                    serializedObject, "EnableNaturalHeadMotion");
                if (!headOverride.boolValue)
                    EditorGUILayout.HelpBox(
                        "Enable Override Mecanim Head in Rig ownership to apply " +
                        "natural head motion.", MessageType.Info);
                using (new EditorGUI.DisabledScope(!enabled.boolValue ||
                    !headOverride.boolValue))
                {
                    inspectorView.Field(serializedObject,
                        "HeadMotionIdleDegrees", "Idle Movement (Degrees)");
                    inspectorView.Field(serializedObject,
                        "HeadMotionSpeechDegrees", "Speech Movement (Degrees)");
                    inspectorView.Field(serializedObject,
                        "HeadMotionExpressionDegrees",
                        "Expression Movement (Degrees)");
                    inspectorView.Field(serializedObject,
                        "HeadMotionFrequency", "Movement Frequency");
                    inspectorView.Field(serializedObject,
                        "HeadMotionEaseTime", "Ease Time");
                }
            }

            using (inspectorView.Section("Procedural eye behavior",
                "Saccades add small, irregular eye movements. Interval Min and Max set the delay range, Max Offset limits angular travel, and Vertical Bias reduces vertical motion relative to horizontal motion. Blinking generates automatic blink expressions; its interval range controls frequency, Duration controls the cycle length, and Blink Curve shapes eyelid closure over that cycle."))
            {
                inspectorView.Field(serializedObject, "EnableSaccades", "Enable Saccades");
                using (new EditorGUI.DisabledScope(!inspectorView.Property(serializedObject, "EnableSaccades").boolValue))
                {
                    inspectorView.Field(serializedObject, "SaccadeIntervalMin", "Saccade Interval Min");
                    inspectorView.Field(serializedObject, "SaccadeIntervalMax", "Saccade Interval Max");
                    inspectorView.Field(serializedObject, "SaccadeMaxOffsetDeg", "Saccade Max Offset (Degrees)");
                    inspectorView.Field(serializedObject, "SaccadeVerticalBias", "Saccade Vertical Bias");
                }
                inspectorView.Field(serializedObject, "EnableBlinking", "Enable Blinking");
                using (new EditorGUI.DisabledScope(!inspectorView.Property(serializedObject, "EnableBlinking").boolValue))
                {
                    inspectorView.Field(serializedObject, "BlinkIntervalMin", "Blink Interval Min");
                    inspectorView.Field(serializedObject, "BlinkIntervalMax", "Blink Interval Max");
                    inspectorView.Field(serializedObject, "BlinkDuration", "Blink Duration");
                    inspectorView.Field(serializedObject, "BlinkCurve", "Blink Curve");
                }
            }

            using (inspectorView.Section("Random idle expressions",
                "Optional. When enabled, an entry from Random Expressions plays every Interval Min to Max seconds, for a little life in the face during idles, like blinking. An entry is one or more expressions that play together, in sync. Pick any channel of this player, or any DNA asset in the project (DNA the bound group does not have is added as an extra channel); type in the picker's filter to list only the matching channels and DNA assets, and a note under each expression says if it cannot move and why. Each expression eases from the value it has now to its Target, holds for a time between Hold Min and Max, then eases back to the value it would otherwise have (an animation, manual or gaze value, or its neutral default). Weight sets how often an entry is picked compared with the others, and Strength Min and Max scale how far toward the targets a play goes. A blink on the same channel still closes the eye. Entries whose channels need an UMA build (texture or mesh effects) rebuild the character while they play, so prefer bone, blendshape and material channels. Off by default; an empty list does nothing."))
            {
                DrawRandomExpressions((DynamicExpressionPlayer)target);
            }

            using (inspectorView.Section("Gaze and look-at",
                "Enable Look At aims the eyes and optionally assists with the head and body toward Look At Target. Min and Max Distance gate activation. Eye Max Angle limits eye-only travel; Head Assist Start and Full Angle blend in head motion. Gaze, Head, Body, and Eyes Weight set their contributions, while Clamp Vertical Angle limits steep up/down targets."))
            {
                inspectorView.Field(serializedObject, "EnableLookAt", "Enable Look At");
                using (new EditorGUI.DisabledScope(!inspectorView.Property(serializedObject, "EnableLookAt").boolValue))
                {
                    inspectorView.Field(serializedObject, "LookAtTarget", "Look At Target");
                    inspectorView.Field(serializedObject, "LookAtMaxDistance", "Maximum Distance");
                    inspectorView.Field(serializedObject, "LookAtMinDistance", "Minimum Distance");
                    inspectorView.Field(serializedObject, "EyeMaxAngle", "Eye Maximum Angle");
                    inspectorView.Field(serializedObject, "HeadAssistStartAngle", "Head Assist Start Angle");
                    inspectorView.Field(serializedObject, "HeadAssistFullAngle", "Head Assist Full Angle");
                    inspectorView.Field(serializedObject, "GazeWeight", "Gaze Weight");
                    inspectorView.Field(serializedObject, "HeadWeight", "Head Weight");
                    inspectorView.Field(serializedObject, "BodyWeight", "Body Weight");
                    inspectorView.Field(serializedObject, "EyesWeight", "Eyes Weight");
                    inspectorView.Field(serializedObject, "ClampVerticalAngle", "Clamp Vertical Angle");
                }
            }

            using (inspectorView.Section("Processing and events",
                "Process Distance skips expression work beyond the camera distance; zero disables distance culling. Build Debounce coalesces rapid DNA-driven changes before requesting a build. Mesh Build Minimum Interval limits repeated mesh-affecting rebuilds. Expression Changed reports effective channel changes, and Group Rebound fires whenever the resolved group is rebound to the avatar."))
            {
                inspectorView.Field(serializedObject, "processDistance", "Process Distance");
                inspectorView.Field(serializedObject, "buildDebounceSeconds", "Build Debounce (Seconds)");
                inspectorView.Field(serializedObject, "meshBuildMinimumInterval", "Mesh Build Minimum Interval");
                inspectorView.Field(serializedObject, "ExpressionChanged", "Expression Changed");
                inspectorView.Field(serializedObject, "GroupRebound", "Group Rebound");
            }
            serializedObject.ApplyModifiedProperties();

            DynamicExpressionPlayer player =
                (DynamicExpressionPlayer)target;

            using (inspectorView.Section("Resolved configuration",
                "Resolved Group is the group currently bound after applying the override and active-race fallback rules. Pending Build shows that rapid expression changes have been coalesced and are waiting for the indicated UMA build phase. Rebind Group and Avatar refreshes all group, race, skeleton, renderer, and expression bindings."))
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.ObjectField("Resolved Group",
                        player.ResolvedGroup, typeof(UMAExpressionGroup), false);
                if (player.UsingTransientLegacyExpressionSet)
                    EditorGUILayout.HelpBox(
                        "Using a per-player transient conversion of the race's " +
                        "legacy Expression Set. Convert it to an Expression Group " +
                        "to author compound DNA effects.",
                        MessageType.Info);

                if (player.expressionGroupOverride == null &&
                    player.ResolvedGroup == null &&
                    player.ExpressionCount == 0)
                    EditorGUILayout.HelpBox(
                        "No group is resolved. Assign an override, set the active " +
                        "race's Expression Group, or use the legacy inline list.",
                        MessageType.Warning);
                if (player.HasPendingBuild)
                    EditorGUILayout.HelpBox("A coalesced expression build is pending: " +
                        player.PendingBuildType, MessageType.Info);

                if (GUILayout.Button("Rebind Group and Avatar"))
                {
                    player.Rebind();
                    EditorUtility.SetDirty(player);
                }
            }

            using (inspectorView.Section("Transient preview",
                "Preview sliders apply the Manual source temporarily so expressions can be inspected without changing the expression assets. Channels containing build-phase effects may regenerate the UMA mesh or textures after the debounce delay. Reset Manual Preview clears only manual preview values; other active sources remain."))
            {
                _showPreview = EditorGUILayout.Foldout(_showPreview,
                    "Show Preview Controls", true);
                if (_showPreview) DrawPreview(player);
            }

            using (inspectorView.Section("Runtime diagnostics",
                "Diagnostics shows each resolved channel's effective value, participating effect phases, affected joint families, and every currently active input source. Use it to identify whether manual input, animation, lip sync, or procedural blinking is winning source resolution."))
            {
                _showDiagnostics = EditorGUILayout.Foldout(_showDiagnostics,
                    "Show Runtime Channels", true);
                if (_showDiagnostics)
                {
                    DrawHeadMotionDiagnostics(player);
                    DrawDiagnostics(player);
                }
            }
        }

        private void DrawRandomExpressions(DynamicExpressionPlayer player)
        {
            inspectorView.Field(serializedObject, "EnableRandomExpressions",
                "Enable Random Expressions");
            bool enabled = inspectorView.Property(serializedObject,
                "EnableRandomExpressions").boolValue;
            using (new EditorGUI.DisabledScope(!enabled))
            {
                inspectorView.Field(serializedObject,
                    "RandomExpressionIntervalMin", "Interval Min (Seconds)");
                inspectorView.Field(serializedObject,
                    "RandomExpressionIntervalMax", "Interval Max (Seconds)");
            }

            SerializedProperty entries = inspectorView.Property(
                serializedObject, "RandomExpressions");
            if (entries == null) return;

            RandomExpressionCatalog catalog =
                RandomExpressionCatalog.Build(player);
            EditorGUILayout.LabelField("Channels",
                catalog.Channels.Count + " from " + catalog.GroupName +
                (catalog.FromPlayer ? "" : " (not bound to the avatar yet)") +
                "; any DNA asset can be added too.",
                EditorStyles.miniLabel);

            if (Application.isPlaying)
                DrawRandomStatus(player);
            if (entries.arraySize == 0)
                EditorGUILayout.HelpBox("No random expressions. Add an entry " +
                    "and pick the expressions it plays.", MessageType.None);

            int removeEntry = -1;
            for (int i = 0; i < entries.arraySize; i++)
            {
                SerializedProperty entry = entries.GetArrayElementAtIndex(i);
                if (DrawRandomEntry(player, entry, i, catalog))
                    removeEntry = i;
            }
            if (removeEntry >= 0)
                entries.DeleteArrayElementAtIndex(removeEntry);

            if (GUILayout.Button(AddRandomEntryContent))
                AddRandomEntry(entries);
        }

        private static void DrawRandomStatus(DynamicExpressionPlayer player)
        {
            int active = player.ActiveRandomExpressionIndex;
            string status;
            if (active >= 0 && active < player.RandomExpressions.Count)
            {
                DynamicExpressionPlayer.RandomExpressionEntry entry =
                    player.RandomExpressions[active];
                status = "Playing \"" + (entry != null ? entry.name : "?") +
                    "\" at " +
                    player.ActiveRandomExpressionWeight.ToString("0.00");
            }
            else if (player.EnableRandomExpressions &&
                player.NextRandomExpressionDelay >= 0f)
                status = "Next in " +
                    player.NextRandomExpressionDelay.ToString("0.0") + " s";
            else status = "Idle";
            EditorGUILayout.LabelField("Status", status, EditorStyles.miniLabel);
        }

        private bool DrawRandomEntry(DynamicExpressionPlayer player,
            SerializedProperty entry, int entryIndex,
            RandomExpressionCatalog catalog)
        {
            bool remove = false;
            SerializedProperty name = entry.FindPropertyRelative("name");
            SerializedProperty channels =
                entry.FindPropertyRelative("expressions");
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    string title = string.IsNullOrWhiteSpace(name.stringValue)
                        ? "Entry " + (entryIndex + 1) : name.stringValue;
                    if (player.ActiveRandomExpressionIndex == entryIndex)
                        title += "  (playing)";
                    entry.isExpanded = EditorGUILayout.Foldout(
                        entry.isExpanded, title, true);
                    using (new EditorGUI.DisabledScope(!Application.isPlaying))
                        if (GUILayout.Button(PlayRandomContent,
                            EditorStyles.miniButtonLeft, GUILayout.Width(50)))
                            player.PlayRandomExpression(entryIndex);
                    if (GUILayout.Button(RemoveRandomEntryContent,
                        EditorStyles.miniButtonRight, GUILayout.Width(60)))
                        remove = true;
                }
                if (!entry.isExpanded || remove) return remove;

                EntryField(entry, "name", "Name");
                EntryField(entry, "weight", "Weight");
                EntryField(entry, "easeInSeconds", "Ease In (Seconds)");
                EntryField(entry, "holdSecondsMin", "Hold Min (Seconds)");
                EntryField(entry, "holdSecondsMax", "Hold Max (Seconds)");
                EntryField(entry, "easeOutSeconds", "Ease Out (Seconds)");
                EntryField(entry, "strengthMin", "Strength Min");
                EntryField(entry, "strengthMax", "Strength Max");

                EditorGUILayout.LabelField("Expressions",
                    EditorStyles.miniBoldLabel);
                int removeChannel = -1;
                for (int c = 0; c < channels.arraySize; c++)
                {
                    SerializedProperty channel =
                        channels.GetArrayElementAtIndex(c);
                    if (DrawRandomChannel(player, channel, catalog))
                        removeChannel = c;
                }
                if (removeChannel >= 0)
                    channels.DeleteArrayElementAtIndex(removeChannel);
                if (channels.arraySize == 0)
                    EditorGUILayout.HelpBox("Add at least one expression.",
                        MessageType.None);
                if (GUILayout.Button(AddRandomChannelContent))
                    AddRandomChannel(channels);
            }
            return remove;
        }

        private static void EntryField(SerializedProperty entry, string path,
            string label)
        {
            SerializedProperty property = entry.FindPropertyRelative(path);
            if (property == null) return;
            GUIContent content = new GUIContent(label, property.tooltip);
            EditorGUILayout.PropertyField(property, content, true);
        }

        private bool DrawRandomChannel(DynamicExpressionPlayer player,
            SerializedProperty channel, RandomExpressionCatalog catalog)
        {
            bool remove = false;
            SerializedProperty id = channel.FindPropertyRelative("expressionId");
            SerializedProperty dnaProperty = channel.FindPropertyRelative("dna");
            SerializedProperty value = channel.FindPropertyRelative("targetValue");
            DNA dna = dnaProperty.objectReferenceValue as DNA;
            using (new EditorGUILayout.HorizontalScope())
            {
                string label = dna != null
                    ? DynamicExpressionPlayer.RandomDNADisplayName(dna)
                    : string.IsNullOrWhiteSpace(id.stringValue)
                        ? "(pick an expression)" : id.stringValue;
                GUIContent content = new GUIContent(label,
                    "Pick any channel of this player, or any DNA asset in the project. Type in the filter at the top to list only the matches.");
                Rect rect = GUILayoutUtility.GetRect(content,
                    EditorStyles.popup, GUILayout.MinWidth(120));
                if (EditorGUI.DropdownButton(rect, content, FocusType.Keyboard))
                    ShowRandomPicker(rect, channel, catalog);
                DrawRandomChannelAmount(value, catalog, id.stringValue, dna);
                if (GUILayout.Button(RemoveRandomChannelContent,
                    EditorStyles.miniButton, GUILayout.Width(22)))
                    remove = true;
            }
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(dnaProperty,
                new GUIContent("DNA", dnaProperty.tooltip));
            EditorGUI.indentLevel--;
            DrawRandomChannelStatus(player, catalog, id.stringValue,
                dnaProperty.objectReferenceValue as DNA);
            return remove;
        }

        private static readonly GUIContent[] RandomDirectionContent =
        {
            new GUIContent("Toward 1",
                "The expression moves from its rest value up toward 1."),
            new GUIContent("Toward 0",
                "The expression moves from its rest value down toward 0.")
        };
        // Direction picked for a two-sided channel whose amount is 0, where
        // the stored value alone cannot say which way it goes.
        private readonly Dictionary<string, bool> randomTowardZero =
            new Dictionary<string, bool>();

        /// <summary>
        /// Draws how far a channel moves as an amount from its rest value (0)
        /// to the full pose (1). A channel that rests between 0 and 1 also
        /// gets a direction, since it moves one way only. The stored target
        /// stays the absolute channel value.
        /// </summary>
        private void DrawRandomChannelAmount(SerializedProperty value,
            RandomExpressionCatalog catalog, string id, DNA dna)
        {
            const float edge = 0.001f;
            float target = Mathf.Clamp01(value.floatValue);
            if (!TryGetRandomRest(catalog, id, dna, out float rest))
            {
                // Unknown channel: no rest value to measure from.
                EditorGUI.BeginChangeCheck();
                float raw = EditorGUILayout.Slider(GUIContent.none, target,
                    0f, 1f);
                if (EditorGUI.EndChangeCheck()) value.floatValue = raw;
                GUI.Label(GUILayoutUtility.GetLastRect(),
                    new GUIContent(string.Empty, value.tooltip));
                return;
            }

            bool twoSided = rest > edge && rest < 1f - edge;
            bool towardZero;
            if (!twoSided) towardZero = rest >= 1f - edge;
            else if (Mathf.Abs(target - rest) > edge) towardZero = target < rest;
            else randomTowardZero.TryGetValue(value.propertyPath, out towardZero);

            EditorGUI.BeginChangeCheck();
            if (twoSided)
                towardZero = EditorGUILayout.Popup(towardZero ? 1 : 0,
                    RandomDirectionContent, GUILayout.Width(78)) == 1;
            float range = towardZero ? rest : 1f - rest;
            float amount = range > 0f
                ? Mathf.Clamp01(Mathf.Abs(target - rest) / range) : 0f;
            amount = EditorGUILayout.Slider(GUIContent.none, amount, 0f, 1f);
            float peak = towardZero
                ? rest - amount * rest : rest + amount * (1f - rest);
            if (EditorGUI.EndChangeCheck())
            {
                value.floatValue = Mathf.Clamp01(peak);
                if (twoSided)
                    randomTowardZero[value.propertyPath] = towardZero;
            }
            // The slider has no label; say what it means over it.
            GUI.Label(GUILayoutUtility.GetLastRect(), new GUIContent(
                string.Empty, "How far the expression goes: 0 is its rest " +
                "pose, 1 is the full pose. This channel rests at " +
                rest.ToString("0.##") + " and peaks at " +
                peak.ToString("0.##") + ". Strength Min and Max scale " +
                "this amount on each play."));
        }

        /// <summary>
        /// The value a random channel rests at: the bound channel's, else the
        /// assigned DNA's default.
        /// </summary>
        private static bool TryGetRandomRest(RandomExpressionCatalog catalog,
            string id, DNA dna, out float rest)
        {
            rest = 0f;
            RandomExpressionCatalog.Channel channel;
            if (dna != null)
            {
                rest = catalog.ByDna.TryGetValue(dna, out channel)
                    ? channel.rest : Mathf.Clamp01(dna.defaultValue);
                return true;
            }
            if (string.IsNullOrWhiteSpace(id) ||
                !catalog.ById.TryGetValue(id, out channel)) return false;
            rest = channel.rest;
            return true;
        }

        /// <summary>
        /// Says why a channel will not move, or what to expect from it, so no
        /// choice is hidden.
        /// </summary>
        private static void DrawRandomChannelStatus(
            DynamicExpressionPlayer player, RandomExpressionCatalog catalog,
            string id, DNA dna)
        {
            RandomExpressionCatalog.Channel channel = null;
            ExpressionEffectPhase phases;
            if (dna != null)
            {
                phases = DynamicExpressionPlayer.GetDNAExpressionPhases(dna);
                if (phases == ExpressionEffectPhase.None)
                {
                    EditorGUILayout.HelpBox("'" + dna.name + "' has no " +
                        "effect the expression player can apply (" +
                        EffectList(dna) + "), so it will not move. Give " +
                        "the DNA a bone, blendshape, material or color " +
                        "effect.", MessageType.Error);
                    return;
                }
                if (!catalog.ByDna.TryGetValue(dna, out channel))
                {
                    EditorGUILayout.HelpBox("'" + dna.name + "' is not in " +
                        catalog.GroupName + ". The player adds it as an " +
                        "extra channel when this list is applied or the " +
                        "entry first plays.", MessageType.Info);
                    DrawBuildWarning(dna.name, phases);
                    return;
                }
            }
            else if (string.IsNullOrWhiteSpace(id))
            {
                return;
            }
            else if (!catalog.ById.TryGetValue(id, out channel))
            {
                EditorGUILayout.HelpBox("'" + id + "' is not a channel of " +
                    "this player (" + catalog.GroupName + "), so it will " +
                    "not move. Pick it again, or assign its DNA so the " +
                    "player adds it.", MessageType.Warning);
                return;
            }

            phases = channel.phases;
            if (phases == ExpressionEffectPhase.None)
            {
                EditorGUILayout.HelpBox("'" + channel.id + "' has no effect " +
                    "the expression player can apply (" +
                    EffectList(channel.dna) + "), so it will not move.",
                    MessageType.Error);
                return;
            }
            DrawBuildWarning(channel.id, phases);
            if ((channel.roles & (ExpressionRole.BlinkLeft |
                ExpressionRole.BlinkRight)) != 0 && player.EnableBlinking)
                EditorGUILayout.HelpBox("Blinks still close over this " +
                    "channel while it plays.", MessageType.None);
            if ((channel.roles & RandomExpressionCatalog.EyeDirectionRoles) != 0
                && (player.EnableLookAt || player.EnableSaccades))
                EditorGUILayout.HelpBox("Gaze and saccades also drive this " +
                    "channel; the random value lays over them.",
                    MessageType.None);
        }

        private static void DrawBuildWarning(string name,
            ExpressionEffectPhase phases)
        {
            if ((phases & BuildPhases) != 0)
                EditorGUILayout.HelpBox("'" + name + "' needs an UMA " +
                    "build (texture, color or mesh effect); the character " +
                    "rebuilds while it plays.", MessageType.Warning);
        }

        private static string EffectList(DNA dna)
        {
            if (dna == null || dna.effects == null || dna.effects.Count == 0)
                return "no effects";
            List<string> names = new List<string>();
            for (int i = 0; i < dna.effects.Count; i++)
            {
                DNAEffect effect = dna.effects[i];
                if (effect == null) continue;
                names.Add(effect.GetType().Name.Replace("DNAEffect_", "") +
                    (effect.enabled ? "" : " (disabled)"));
            }
            return names.Count == 0 ? "no effects" : string.Join(", ", names);
        }

        private static void ShowRandomPicker(Rect rect,
            SerializedProperty channel, RandomExpressionCatalog catalog)
        {
            SerializedObject owner = channel.serializedObject;
            string idPath = channel.FindPropertyRelative("expressionId")
                .propertyPath;
            string dnaPath = channel.FindPropertyRelative("dna").propertyPath;
            PopupWindow.Show(rect, new RandomExpressionPicker(catalog, (channelId, dna) =>
            {
                owner.Update();
                SerializedProperty id = owner.FindProperty(idPath);
                SerializedProperty dnaProperty = owner.FindProperty(dnaPath);
                if (id == null || dnaProperty == null) return;
                if (dna != null &&
                    catalog.ByDna.TryGetValue(dna,
                        out RandomExpressionCatalog.Channel bound) &&
                    !bound.extra)
                {
                    // The bound group has this DNA: use its channel ID.
                    id.stringValue = bound.id;
                    dnaProperty.objectReferenceValue = null;
                }
                else if (dna != null)
                {
                    id.stringValue = dna.name;
                    dnaProperty.objectReferenceValue = dna;
                }
                else
                {
                    id.stringValue = channelId;
                    dnaProperty.objectReferenceValue = null;
                }
                owner.ApplyModifiedProperties();
            }));
        }

        private static void AddRandomEntry(SerializedProperty entries)
        {
            int index = entries.arraySize;
            entries.arraySize = index + 1;
            SerializedProperty entry = entries.GetArrayElementAtIndex(index);
            // New array elements copy the previous one, or are zeroed when
            // first; set the defaults explicitly.
            entry.FindPropertyRelative("name").stringValue =
                "Random Expression " + (index + 1);
            entry.FindPropertyRelative("expressions").arraySize = 0;
            entry.FindPropertyRelative("weight").floatValue = 1f;
            entry.FindPropertyRelative("easeInSeconds").floatValue = 0.35f;
            entry.FindPropertyRelative("holdSecondsMin").floatValue = 0.4f;
            entry.FindPropertyRelative("holdSecondsMax").floatValue = 1.2f;
            entry.FindPropertyRelative("easeOutSeconds").floatValue = 0.6f;
            entry.FindPropertyRelative("strengthMin").floatValue = 1f;
            entry.FindPropertyRelative("strengthMax").floatValue = 1f;
            entry.isExpanded = true;
        }

        private static void AddRandomChannel(SerializedProperty channels)
        {
            int index = channels.arraySize;
            channels.arraySize = index + 1;
            SerializedProperty channel = channels.GetArrayElementAtIndex(index);
            channel.FindPropertyRelative("expressionId").stringValue = "";
            channel.FindPropertyRelative("dna").objectReferenceValue = null;
            channel.FindPropertyRelative("targetValue").floatValue = 1f;
        }

        private static void DrawHeadMotionDiagnostics(
            DynamicExpressionPlayer player)
        {
            EditorGUILayout.LabelField("Natural Head Motion",
                EditorStyles.miniBoldLabel);
            EditorGUI.indentLevel++;
            EditorGUILayout.LabelField("Applied",
                player.NaturalHeadMotionActive ? "Yes" : "No",
                EditorStyles.miniLabel);
            EditorGUILayout.LabelField("Offset (Degrees)",
                player.NaturalHeadMotionOffset.ToString("F3"),
                EditorStyles.miniLabel);
            EditorGUILayout.LabelField("Speech / Expression Energy",
                player.NaturalHeadMotionSpeechEnergy.ToString("0.000") +
                " / " +
                player.NaturalHeadMotionExpressionEnergy.ToString("0.000"),
                EditorStyles.miniLabel);
            EditorGUI.indentLevel--;
            EditorGUILayout.Space(2f);
        }

        private static void DrawPreview(DynamicExpressionPlayer player)
        {
            if (player.ExpressionCount == 0)
            {
                EditorGUILayout.HelpBox("No resolved channels.", MessageType.None);
                return;
            }
            const ExpressionEffectPhase buildPhases =
                ExpressionEffectPhase.BuildAfterRecipe |
                ExpressionEffectPhase.BuildPreApply |
                ExpressionEffectPhase.BuildApply |
                ExpressionEffectPhase.BuildPostApply;
            for (int i = 0; i < player.ExpressionCount; i++)
                if ((player.GetExpressionPhases(i) & buildPhases) != 0)
                {
                    EditorGUILayout.HelpBox(
                        "One or more preview channels require an UMA build. " +
                        "Slider changes are debounced and may regenerate " +
                        "textures or meshes.",
                        MessageType.Warning);
                    break;
                }
            for (int i = 0; i < player.ExpressionCount; i++)
            {
                player.TryGetExpression(i, out float value);
                EditorGUI.BeginChangeCheck();
                float next = EditorGUILayout.Slider(
                    player.GetExpressionId(i), value, 0f, 1f);
                if (EditorGUI.EndChangeCheck())
                {
                    player.SetExpression(i, next, ExpressionSource.Manual);
                    player.EditorSimulateOnce();
                    SceneView.RepaintAll();
                }
            }
            if (GUILayout.Button("Reset Manual Preview"))
            {
                player.ResetAllExpressions(ExpressionSource.Manual);
                player.EditorSimulateOnce();
            }
        }

        private static void DrawDiagnostics(DynamicExpressionPlayer player)
        {
            if (player.ExpressionCount == 0) return;
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("ID", EditorStyles.miniBoldLabel);
            GUILayout.Label("Value", EditorStyles.miniBoldLabel,
                GUILayout.Width(45));
            GUILayout.Label("Lanes", EditorStyles.miniBoldLabel,
                GUILayout.Width(145));
            GUILayout.Label("Joints", EditorStyles.miniBoldLabel,
                GUILayout.Width(70));
            EditorGUILayout.EndHorizontal();
            for (int i = 0; i < player.ExpressionCount; i++)
            {
                player.TryGetExpression(i, out float value);
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(player.GetExpressionId(i));
                GUILayout.Label(value.ToString("0.000"), GUILayout.Width(45));
                GUILayout.Label(player.GetExpressionPhases(i).ToString(),
                    EditorStyles.miniLabel, GUILayout.Width(145));
                GUILayout.Label(
                    player.GetExpressionAffectedJoints(i).ToString(),
                    EditorStyles.miniLabel, GUILayout.Width(70));
                EditorGUILayout.EndHorizontal();

                EditorGUI.indentLevel++;
                for (ExpressionSource source = ExpressionSource.Manual;
                     source <= ExpressionSource.ProceduralBlink; source++)
                {
                    if (player.TryGetSourceValue(i, source,
                        out float sourceValue, out bool active) && active)
                        EditorGUILayout.LabelField(source.ToString(),
                            sourceValue.ToString("0.000"),
                            EditorStyles.miniLabel);
                }
                EditorGUI.indentLevel--;
            }
        }
    }
}
#endif
