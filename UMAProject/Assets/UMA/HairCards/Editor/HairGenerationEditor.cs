using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UMA.HairCards.Editor
{
    internal static partial class HairGenerationEditor
    {
        internal static SerializedProperty GroupProperty(SerializedObject serialized, HairCardStage stage, HairGroup group)
            => serialized.FindProperty("groups").GetArrayElementAtIndex(stage.Groom.Groups.IndexOf(group));

        private static SerializedProperty PopulationProperty(SerializedProperty group, HairGroup owner, HairGenerationStage population)
        {
            var pipeline = group.FindPropertyRelative("generation");
            return population == owner.generation.cards ? pipeline.FindPropertyRelative("cards") :
                pipeline.FindPropertyRelative("clumps").GetArrayElementAtIndex(owner.generation.clumps.IndexOf(population));
        }
        private static void Field(SerializedProperty owner, string field, string label, string tip = null)
            => EditorGUILayout.PropertyField(owner.FindPropertyRelative(field), new GUIContent(label, tip), true);
        private static void Apply(SerializedObject serialized, HairCardStage stage)
        {
            if (serialized.ApplyModifiedProperties()) HairGroomCommands.Commit(stage.Groom, HairPreviewChange.Evaluation);
        }

        internal static void DrawOverview(HairCardStage stage, HairGroup group)
        {
            using var serialized = new SerializedObject(stage.Groom);
            var generation = GroupProperty(serialized, stage, group).FindPropertyRelative("generation");
            Field(generation, "enabled", "Generation pipeline", "Use generated populations from scalp guides or editable forms. Disable to use children-per-guide; neither set of settings is lost.");
            Apply(serialized, stage);
            if (!group.generation.enabled)
            {
                EditorGUILayout.HelpBox("Using children-per-guide. For the swept-clump hairstyle, choose Presets: Swept Clumps above. It preserves your authored guides and sculpt passes.", MessageType.Info);
                return;
            }
            if (group.generation.cards.source != HairPopulationSource.Scalp)
            {
                EditorGUILayout.HelpBox("Form-driven hair: select the generated population below this node to adjust density, braid/panel settings, or add modifiers. Select its form under Shared Helpers to edit control points. Sculpt passes are not inputs; enable Use painted root density on the population to mask its roots with Growth / Density.", MessageType.Info);
                foreach (var population in group.generation.clumps) if (population != null) DrawCount(stage, population);
                DrawCount(stage, group.generation.cards); return;
            }
            EditorGUILayout.HelpBox("Shape a few guides, generate clump guides, then fill them with cards. Select a population in the Groom Outliner to tune it. Use Inspect Population in its Properties to see its output; Final Hair returns to the finished result.", MessageType.Info);
            EditorGUILayout.LabelField("Generation order", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"{group.guides.Count:N0} authored guides", EditorStyles.wordWrappedLabel);
            foreach (var population in group.generation.clumps) if (population != null) DrawCount(stage, population);
            DrawCount(stage, group.generation.cards);
            EditorGUILayout.HelpBox("More guides add control, not necessarily more hair. Card density is independent of how many control guides you authored.", MessageType.None);
        }

        private static HairPopulationInfo Info(HairCardStage stage, HairGenerationStage population)
            => stage.Evaluation?.populations.Find(p => p.stageId == population.Id);
        private static void DrawCount(HairCardStage stage, HairGenerationStage population)
        {
            var info = Info(stage, population);
            string result = !population.enabled ? "bypassed" : info == null ? "not evaluated" : $"{info.outputCount:N0} curves";
            EditorGUILayout.LabelField("   ↓ " + population.name, result);
        }

        internal static void DrawPopulation(HairCardStage stage, HairGroomNode node)
        {
            var population = node.Population; var info = Info(stage, population);
            if (info != null && population.source == HairPopulationSource.Scalp)
            {
                EditorGUILayout.HelpBox($"{info.inputCount:N0} input guides → {info.outputCount:N0} {(population == node.Group.generation.cards ? "cards" : "clump guides")}\n" +
                    (info.rootsReused ? "Scalp roots cached" : "Scalp roots regenerated") + (info.neighborsReused ? " · neighbor weights cached" : "") + $" · {info.milliseconds:F1} ms for this stage", MessageType.None);
                if (info.rejectedInfluences > 0)
                    EditorGUILayout.HelpBox($"{info.rejectedInfluences:N0} {(info.rejectedInfluences == 1 ? "root cannot" : "roots cannot")} find a compatible guide. Add guides in those areas, increase Influence Radius, or review Part Regions under Root placement.", MessageType.Warning);
                if (info.surfaceRoots < population.count)
                    EditorGUILayout.LabelField("Painted density and minimum spacing can reduce the requested count.", EditorStyles.wordWrappedMiniLabel);
            }
            using var serialized = new SerializedObject(stage.Groom);
            var property = PopulationProperty(GroupProperty(serialized, stage, node.Group), node.Group, population);
            Field(property, "enabled", "Active"); Field(property, "name", "Name");
            Field(property, "source", "Generate from", "Scalp interpolates authored guides. Painted Scalp generates roots directly from painting for Gather. Grid Panels, Braid and Bun use shared form helpers.");
            var count = property.FindPropertyRelative("count");
            count.intValue = Mathf.Clamp(EditorGUILayout.DelayedIntField(new GUIContent("Count at full density",
                population.source == HairPopulationSource.Scalp || population.source == HairPopulationSource.PaintedScalp
                    ? "Independent of authored-guide count. Press Enter to regenerate; a softer Growth / Density map reduces the population."
                    : "Total shared across assigned forms. Use painted root density optionally masks these roots; authored-guide count is independent. Press Enter to regenerate."), count.intValue), 1, 20000);
            if ((HairPopulationSource)property.FindPropertyRelative("source").enumValueIndex == HairPopulationSource.PaintedScalp)
            {
                HairGatherEditor.PaintedPopulation(stage, property);
                Apply(serialized, stage); return;
            }
            if ((HairPopulationSource)property.FindPropertyRelative("source").enumValueIndex != HairPopulationSource.Scalp)
            {
                Apply(serialized, stage);
                HairFormEditor.DrawPopulation(stage, population, property);
                Apply(serialized, stage); return;
            }
            if (population == node.Group.generation.cards && node.Group.profile != null)
            {
                var profile = node.Group.profile;
                if (profile.Shape == HairCardShape.Ribbon)
                {
                    var activeLod = stage.Groom.Lods.Find(item => item.level == stage.LodLevel);
                    int samples = activeLod?.ResolveSampleCount(profile) ?? profile.SamplesPerCard;
                    int trianglesPerCard = (samples - 1) * profile.RibbonSpans * 2 * (profile.DoubleSided ? 2 : 1);
                    EditorGUILayout.LabelField($"LOD {stage.LodLevel} sampling ceiling: {samples - 1} segments/card × {profile.RibbonSpans} width spans" +
                        $" → up to {trianglesPerCard:N0} triangles/card; {(long)count.intValue * trianglesPerCard:N0} for this group.", EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.LabelField("Adjust length segments in Geometry & Vertex Colors → Profile samples, or the active LOD override (points = segments + 1). Growth, spacing, LOD density and simplification can reduce this ceiling.", EditorStyles.wordWrappedMiniLabel);
                }
            }
            Field(property, "clump", "Follow parent clump", "0 blends neighboring flow at the new scalp root. 1 pulls toward the closest compatible parent's curved centerline. Roots and segment lengths stay fixed.");
            Field(property, "clumpAlongStrand", "Root → tip clumping");
            Field(property, "clumpSpread", "Clump separation", "Retain a fraction of the roots' separation at the curved clump centerline. Avoids collapsing every strand onto one centerline.");
            Field(property, "splitTips", "Split tips", "Relax clumping through the last 30% of the strand, keeping the incoming blended flow and original segment lengths.");
            Field(property, "rootInfluence", "Root bending", "0 protects bending at the base; 1 allows full response. Root position is always anchored.");
            var rootFoldout = property.FindPropertyRelative("minimumSpacing");
            if (HairSimpleMode.ShowAdvancedSection(HairSimpleMode.PopulationRootPlacement, !string.IsNullOrEmpty(property.FindPropertyRelative("partMapId").stringValue))) {
            rootFoldout.isExpanded = EditorGUILayout.Foldout(rootFoldout.isExpanded, "Root placement & guide influence", true);
            if (rootFoldout.isExpanded)
            {
                Field(property, "minimumSpacing", "Minimum spacing (m)"); Field(property, "uniformity", "Uniformity");
                Field(property, "neighbors", "Blended neighbors"); Field(property, "influenceRadius", "Influence radius (m)");
                Field(property, "surfaceConform", "Follow scalp curvature", "Transport neighboring guide shapes into each new root's surface frame. Reduces strands sinking into curved areas between guides.");
                Field(property, "minimumNormalDot", "Surface compatibility", "Minimum dot product of root normals. Higher values prevent front/back blending, but may need more authored guides.");
                MapPopup(property.FindPropertyRelative("partMapId"), node.Group, "Part regions", "Optional map: paint different sides near 0 and 1 to prevent interpolation across the part.");
            }
            }
            var variation = property.FindPropertyRelative("lengthVariation");
            variation.isExpanded = EditorGUILayout.Foldout(variation.isExpanded, "Natural variation & flyaways", true);
            if (variation.isExpanded)
            {
                Field(property, "lengthVariation", "Length variation"); Field(property, "widthVariation", "Width variation");
                Field(property, "tiltVariation", "Tilt variation (degrees)"); Field(property, "parentCoherence", "Keep clumps related");
                Field(property, "flyawayFraction", "Flyaway fraction"); Field(property, "flyawayAmplitude", "Flyaway amplitude (m)"); Field(property, "seed", "Seed");
            }
            var hairline = property.FindPropertyRelative("hairline");
            Field(hairline, "enabled", "Refine hairline");
            if (hairline.FindPropertyRelative("enabled").boolValue)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    Field(hairline, "distance", "Transition distance (m)"); Field(hairline, "edgeLength", "Edge length multiplier");
                    Field(hairline, "edgeWidth", "Edge width multiplier"); Field(hairline, "edgeDensity", "Edge density multiplier");
                    Field(hairline, "alignFacing", "Outward facing"); Field(hairline, "inwardLean", "Lean into growth area");
                }
                EditorGUILayout.LabelField("Uses the painted growth boundary, including on a closed head mesh.", EditorStyles.wordWrappedMiniLabel);
            }
            var advanced = property.FindPropertyRelative("shapeSamples");
            if (HairSimpleMode.ShowAdvancedSection(HairSimpleMode.PopulationShapeResolution))
            advanced.isExpanded = EditorGUILayout.Foldout(advanced.isExpanded, "Advanced shape resolution", true);
            else HairSimpleMode.DrawHiddenHint();
            if (advanced.isExpanded && HairSimpleMode.ShowAdvancedSection(HairSimpleMode.PopulationShapeResolution))
            {
                Field(property, "shapeSamples", "Shape control points");
                EditorGUILayout.LabelField("Independent of card tessellation and preview quality. Usually leave at 16; changing this can alter fine deformation.", EditorStyles.wordWrappedMiniLabel);
            }
            Apply(serialized, stage);
        }

        private static void MapPopup(SerializedProperty property, HairGroup group, string label, string tooltip = null)
        {
            var labels = new System.Collections.Generic.List<string> { "None" };
            var ids = new System.Collections.Generic.List<string> { string.Empty };
            foreach (var map in group.maps) if (map != null) { labels.Add(map.DisplayName); ids.Add(map.Id); }
            string old = property.stringValue ?? string.Empty;
            if (!ids.Contains(old)) { labels.Add("Missing map (choose replacement)"); ids.Add(old); }
            int choice = EditorGUILayout.Popup(new GUIContent(label, tooltip), ids.IndexOf(old), labels.ToArray());
            property.stringValue = ids[choice];
        }

        internal static void DrawModifierFields(HairCardStage stage, HairModifierSettings modifier)
        {
            var node = stage.SelectedNode;
            using var serialized = new SerializedObject(stage.Groom);
            var group = GroupProperty(serialized, stage, node.Group);
            SerializedProperty list = node.Population != null ? PopulationProperty(group, node.Group, node.Population).FindPropertyRelative("modifiers") :
                group.FindPropertyRelative("sculptLayers").GetArrayElementAtIndex(node.Group.sculptLayers.IndexOf(node.Layer)).FindPropertyRelative("modifiers");
            int index = node.Population != null ? node.Population.modifiers.IndexOf(modifier) : node.Layer.modifiers.IndexOf(modifier);
            if (index < 0) return;
            var property = list.GetArrayElementAtIndex(index);
            if (modifier.type == HairModifierType.Gather) HairGatherEditor.Modifier(stage, property);
            if (modifier.type == HairModifierType.Ringlets)
            {
                var ringlets = property.FindPropertyRelative("ringlets");
                EditorGUILayout.LabelField("Ringlet shape", EditorStyles.boldLabel);
                Field(ringlets, "spacingMode", "Curl spacing mode");
                if ((HairRingletSpacingMode)ringlets.FindPropertyRelative("spacingMode").enumValueIndex == HairRingletSpacingMode.TurnsPerStrand)
                    Field(ringlets, "turns", "Turns per strand", "Complete turns along the incoming centerline, before seeded variation.");
                else
                {
                    var spacing = ringlets.FindPropertyRelative("turnSpacing");
                    spacing.floatValue = EditorGUILayout.Slider(new GUIContent("Distance per turn (mm)", "Constant curl pitch across short and long strands, measured on the incoming envelope. At most 20 turns per strand."), spacing.floatValue * 1000f, 3f, 150f) * .001f;
                }
                Field(ringlets, "rootRamp", "Straight root reach", "Fraction of the strand over which curl radius eases in. The root stays exactly anchored.");
                Field(ringlets, "tipRadius", "Tip radius multiplier");
                Field(ringlets, "lengthMode", "Length behavior");
                using (new EditorGUI.DisabledScope(modifier.ringlets.lengthMode != HairRingletLengthMode.KeepEnvelope))
                    Field(ringlets, "centerlineSmoothing", "Smooth centerline", "Envelope mode: rounds transitions between the input controls without moving them. Length-preserving mode retains the input polyline.");
                EditorGUILayout.HelpBox("Keep Envelope wraps curls around the incoming silhouette and adds strand length. Preserve Strand Length contracts the silhouette instead. Neither edits authored guides. Comb the upstream Sculpt Pass; tune curls here.", MessageType.Info);
                Field(ringlets, "radiusVariation", "Radius variation"); Field(ringlets, "turnVariation", "Turn variation");
                Field(ringlets, "phaseVariation", "Start-angle variation"); Field(ringlets, "reverseFraction", "Reverse curl fraction");
                Field(ringlets, "clumpCoherence", "Keep clumps related");
                Field(ringlets, "radialFacing", "Face around curl", "Orient ribbons outward around each ringlet instead of keeping a flat scalp-facing ribbon.");
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Curl mesh detail", EditorStyles.boldLabel);
                Field(ringlets, "optimizeCards", "Error-based ribbon sampling", "Keep the detailed curl shape, but spend mesh segments only where its silhouette, width or facing needs them. Does not change guides, curl radius, spacing or seeds.");
                bool optimize = ringlets.FindPropertyRelative("optimizeCards").boolValue;
                using (new EditorGUI.DisabledScope(!optimize))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        void Preset(string label, float error, float facing, int maximum)
                        {
                            if (!GUILayout.Button(label)) return;
                            ringlets.FindPropertyRelative("cardShapeError").floatValue = error;
                            ringlets.FindPropertyRelative("cardFacingError").floatValue = facing;
                            ringlets.FindPropertyRelative("cardMaxSamples").intValue = maximum;
                        }
                        Preset("Economy", .0025f, 25f, 48); Preset("Balanced", .002f, 18f, 64); Preset("Close-up", .001f, 12f, 128);
                    }
                    var error = ringlets.FindPropertyRelative("cardShapeError");
                    error.floatValue = EditorGUILayout.Slider(new GUIContent("Shape error (mm)", "Maximum sampled deviation of the centerline and ribbon edges from the detailed curve, in source-local millimeters. Higher = fewer triangles. A tight segment cap can prevent reaching this target."), error.floatValue * 1000f, .1f, 10f) * .001f;
                    Field(ringlets, "cardFacingError", "Facing error (degrees)", "Allowed shading-frame interpolation error. Higher = fewer segments. Detailed-curve frames are retained to avoid coarse-sampling twists.");
                    var cap = ringlets.FindPropertyRelative("cardMaxSamples");
                    cap.intValue = 1 + EditorGUILayout.IntSlider(new GUIContent("Maximum segments / card", "A hard per-card limit, not a target to fill. The active LOD/profile may impose a lower cap."), cap.intValue - 1, 3, 255);
                }
                var lod = stage.Groom.Lods.Find(item => item.level == stage.LodLevel);
                int samples = lod != null ? lod.ResolveSampleCount(node.Group.profile) : node.Group.profile?.SamplesPerCard ?? 12;
                if (optimize)
                {
                    EditorGUILayout.LabelField($"LOD/profile cap: {samples - 1} segments/card. Error-based sampling replaces the profile's uniform/adaptive count estimate; its cap still applies.", EditorStyles.wordWrappedMiniLabel);
                    if (node.Group.profile?.Shape == HairCardShape.TaperedTube)
                        EditorGUILayout.HelpBox("Curl ribbon reduction applies to Ribbon profiles only. Tubes keep profile sampling.", MessageType.Info);
                }
                if (stage.MeshBuild != null)
                {
                    int cards = 0, triangles = 0, limited = 0;
                    foreach (var card in stage.MeshBuild.cards)
                        if (card.curve?.groupId == node.Group.Id)
                        { cards++; triangles += card.triangleCount; if (card.samplingLimited) limited++; }
                    EditorGUILayout.LabelField($"Current group preview: {cards:N0} cards · {triangles:N0} triangles", EditorStyles.boldLabel);
                    if (limited > 0) EditorGUILayout.HelpBox($"{limited:N0} cards reached a sampling limit before meeting the error target. Raise Maximum segments / card or the LOD/profile cap, or relax the error targets. Draft intentionally limits detail.", MessageType.Warning);
                    EditorGUILayout.LabelField("Counts reflect the last rebuilt preview, including other operations in this group. They update when the preview rebuilds.", EditorStyles.wordWrappedMiniLabel);
                }
                var shapeQuality = ringlets.FindPropertyRelative("pointsPerTurn");
                if (HairSimpleMode.ShowAdvancedSection(HairSimpleMode.RingletCurveConstruction))
                shapeQuality.isExpanded = EditorGUILayout.Foldout(shapeQuality.isExpanded, "Advanced curve construction", true);
                if (shapeQuality.isExpanded && HairSimpleMode.ShowAdvancedSection(HairSimpleMode.RingletCurveConstruction))
                {
                    Field(ringlets, "pointsPerTurn", "Shape points per turn", "Construction quality, not the output polygon budget. Normally leave at 12; changing it can alter the procedural shape. Original frozen points are retained. Maximum 256 shape points.");
                    EditorGUILayout.LabelField("Use Curl mesh detail to reduce polygons without reshaping the curl. Construction quality is independent of render LOD.", EditorStyles.wordWrappedMiniLabel);
                }
            }
            if (modifier.type == HairModifierType.Clump)
                Field(property, "clumpRadius", "Clump size (m)", "Select local centerlines from the incoming population. Smaller values produce more, narrower clumps.");
            if (modifier.type == HairModifierType.Noise)
            {
                Field(property, "strandAlignedNoise", "Strand-aligned 2D", "Follows a transported frame along the strand. Separate sideways/outward motion, no axial noise. Off retains the original noise behavior.");
                if (property.FindPropertyRelative("strandAlignedNoise").boolValue)
                {
                    var normal = property.FindPropertyRelative("noiseNormalAmplitude");
                    EditorGUI.BeginChangeCheck();
                    float normalMillimeters = EditorGUILayout.FloatField(new GUIContent("Outward amplitude (mm)", "Motion out of the local strand plane; may also dip inward. Enable Prevent scalp penetration in Card Geometry."), normal.floatValue * 1000);
                    if (EditorGUI.EndChangeCheck()) normal.floatValue = Mathf.Max(0, normalMillimeters) * .001f;
                    var frequency = property.FindPropertyRelative("noiseFrequency");
                    float wavelength = 1000f / Mathf.Max(.01f, frequency.floatValue);
                    EditorGUI.BeginChangeCheck();
                    wavelength = EditorGUILayout.FloatField(new GUIContent("Wavelength (mm)", "Physical size of the waves in source-mesh units. Larger = broad waves, smaller = fine irregularity."), wavelength);
                    if (EditorGUI.EndChangeCheck()) frequency.floatValue = 1000f / Mathf.Max(.1f, wavelength);
                    Field(property, "noiseRootFade", "Root fade (strand fraction)", "Smoothly introduces noise over this fraction of the strand. Root Influence provides additional base protection.");
                    EditorGUILayout.LabelField("Roots and segment lengths stay fixed. Use a broad shared wave, then a smaller independent Noise for fine variation. Shape control points resolve the waves; Card Geometry controls the rendered polygon budget.", EditorStyles.wordWrappedMiniLabel);
                }
                else Field(property, "noiseFrequency", "Noise cycles / meter");
                Field(property, "noiseParentCoherence", "Shared clump noise");
                EditorGUILayout.LabelField("Continuous strand-space noise. Preview tessellation does not reseed the hairstyle.", EditorStyles.wordWrappedMiniLabel);
            }
            if (modifier.type == HairModifierType.SurfaceBend)
            {
                Field(property, "bendProfile", "Root → tip bend profile", "Multiplies Bend angle along the strand. 1 = full angle, 0 = original direction, negative = reverse bend. Independent of the influence curve.");
                EditorGUILayout.HelpBox("Bends each segment away from the scalp in the strand's transported local frame. Positive angles lift; negative angles turn back toward the scalp. Roots, freeze and segment lengths are preserved. Use a painted mask for the forelock, and Length before Bend for a taller flip. Enable Prevent scalp penetration on the finished cards.", MessageType.Info);
            }
            var mask = property.FindPropertyRelative("mask");
            mask.isExpanded = EditorGUILayout.Foldout(mask.isExpanded, "Where this modifier applies", true);
            if (mask.isExpanded)
            {
                MapPopup(property.FindPropertyRelative("maskMapId"), node.Group, "Painted mask");
                Field(mask, "useLength", "Filter by strand length");
                if (mask.FindPropertyRelative("useLength").boolValue) Field(mask, "lengthRange", "Length 0 → 1 (m)");
                Field(mask, "useHairline", "Filter by hairline distance");
                if (mask.FindPropertyRelative("useHairline").boolValue) Field(mask, "hairlineRange", "Distance 0 → 1 (m)");
                Field(mask, "randomVariation", "Random mask variation"); Field(mask, "parentCoherence", "Shared clump mask");
                Field(mask, "remap", "Remap mask"); Field(mask, "invert", "Invert result");
                EditorGUILayout.LabelField("Filters multiply together, then remap/invert. A missing assigned map is treated as zero. Use Show Mask above: dark = protected, bright = affected.", EditorStyles.wordWrappedMiniLabel);
            }
            Apply(serialized, stage);
        }

        internal static void DrawRibbonProfile(HairCardStage stage, HairCardProfileAsset profile)
        {
            int optimized = 0, ordinary = 0;
            if (stage.Evaluation != null) foreach (var curve in stage.Evaluation.curves)
                if (curve.profile == profile) { if (curve.ribbonReduction.enabled) optimized++; else ordinary++; }
            if (optimized > 0 && profile.Shape == HairCardShape.Ribbon)
                EditorGUILayout.HelpBox($"{optimized:N0} preview cards using this profile take their mesh detail from Ringlets. The profile sample cap still applies. The length/angle estimate below applies only to ordinary, non-optimized cards ({ordinary:N0} in this preview).", MessageType.Info);
            EditorGUI.BeginChangeCheck();
            int spans = EditorGUILayout.IntSlider("Cross-width spans", profile.RibbonSpans, 1, 4);
            float camber;
            using (new EditorGUI.DisabledScope(spans == 1)) camber = EditorGUILayout.Slider("Ribbon roundness", profile.RibbonCamber, 0f, 0.5f);
            float normalBlend = EditorGUILayout.Slider(new GUIContent("Volume normal blend", "0 lights every card as its own flat strip. Higher values bend the normals toward the head so the cards shade as one mass."), profile.VolumeNormalBlend, 0f, 1f);
            HairCardNormalSource normalSource = profile.VolumeNormalSource;
            using (new EditorGUI.DisabledScope(normalBlend <= 0f)) normalSource = (HairCardNormalSource)EditorGUILayout.EnumPopup("Bend normals toward", normalSource);
            bool adaptive = EditorGUILayout.Toggle("Adaptive card segments", profile.AdaptiveSampling);
            float length = profile.MaximumSegmentLength, angle = profile.MaximumSegmentAngle;
            if (adaptive)
            {
                length = EditorGUILayout.Slider("Maximum segment (mm)", length * 1000f, 1f, 50f) * 0.001f;
                angle = EditorGUILayout.Slider("Bend per segment (degrees)", angle, 2f, 60f);
                EditorGUILayout.LabelField("Length and curvature choose the segment budget, capped by the current LOD/profile samples. Two spans and roundness 0.2 make a gently arched ribbon.", EditorStyles.wordWrappedMiniLabel);
            }
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(profile, "Edit Hair Ribbon Shape"); profile.ConfigureRibbon(spans, camber, adaptive, length, angle); profile.ConfigureNormals(normalSource, normalBlend);
                EditorUtility.SetDirty(profile); stage.TrackResourceEdit(profile); stage.QueuePreviewChange(HairPreviewChange.Geometry);
            }
        }

        /// <summary>Active group only. Each card falls in one layer by its stable seed, so editing
        /// shares re-deals cards between layers without moving any root.</summary>
        internal static void DrawCardLayers(HairCardStage stage, HairGroup group)
        {
            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField(new GUIContent("Card layers", "Split this group's cards into shells: a wide dense base on the scalp, thinner break-up cards above it, narrow flyaways on top. No layers means one plain card set."), EditorStyles.boldLabel);
            List<HairCardLayer> layers = group.cardLayers;
            float total = 0f;
            foreach (HairCardLayer layer in layers) total += Mathf.Max(0f, layer.share);
            int remove = -1;
            for (int i = 0; i < layers.Count; i++)
            {
                HairCardLayer layer = layers[i];
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUI.BeginChangeCheck();
                    string name;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label($"Layer {i + 1}:", EditorStyles.boldLabel, GUILayout.Width(58f));
                        name = EditorGUILayout.DelayedTextField(layer.name);
                        GUILayout.Label(total > 1e-6f ? $"{layer.share / total * 100f:0}% of cards" : "unused", EditorStyles.miniLabel, GUILayout.Width(86f));
                        if (GUILayout.Button(new GUIContent("×", "Remove this layer"), EditorStyles.miniButton, GUILayout.Width(22f))) remove = i;
                    }
                    float share = EditorGUILayout.Slider(new GUIContent("Share", "Relative share of this group's cards."), layer.share, 0f, 1f);
                    float width = EditorGUILayout.Slider(new GUIContent("Width ×", "Multiplies the card profile's width."), layer.widthScale, 0.05f, 4f);
                    float liftMm = EditorGUILayout.Slider(new GUIContent("Lift (mm)", "Moves these cards outward from the head. Fades in over the first quarter of each card, so roots stay on the scalp."), layer.lift * 1000f, 0f, 30f);
                    string tag = EditorGUILayout.DelayedTextField(new GUIContent("Strip tag", "Use only atlas UV sets with this tag (set tags in Materials & UVs). Empty, or no match, uses the group's normal UV sets."), layer.stripTag ?? string.Empty);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(stage.Groom, "Edit Hair Card Layer");
                        layer.name = name; layer.share = share; layer.widthScale = width; layer.lift = liftMm * 0.001f; layer.stripTag = tag.Trim();
                        HairGroomCommands.Commit(stage.Groom);
                    }
                }
            }
            if (remove >= 0)
            {
                Undo.RecordObject(stage.Groom, "Remove Hair Card Layer");
                layers.RemoveAt(remove); HairGroomCommands.Commit(stage.Groom); GUIUtility.ExitGUI();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Add layer", EditorStyles.miniButtonLeft))
                {
                    Undo.RecordObject(stage.Groom, "Add Hair Card Layer");
                    layers.Add(new HairCardLayer { name = "New layer" }); HairGroomCommands.Commit(stage.Groom);
                }
                if (GUILayout.Button(new GUIContent($"Use {ObjectNames.NicifyVariableName(group.role.ToString())} defaults", "Replace the layers with the starting set for this group's role."), EditorStyles.miniButtonRight))
                {
                    Undo.RecordObject(stage.Groom, "Reset Hair Card Layers");
                    group.cardLayers = HairCardLayer.DefaultsFor(group.role); HairGroomCommands.Commit(stage.Groom);
                }
            }
            if (layers.Count > 0 && group.atlas != null)
            {
                foreach (HairCardLayer layer in layers)
                {
                    if (string.IsNullOrEmpty(layer.stripTag) || group.atlas.regions.Exists(r => r?.tags != null && System.Array.IndexOf(r.tags, layer.stripTag) >= 0)) continue;
                    EditorGUILayout.HelpBox($"No UV set in this group's atlas is tagged '{layer.stripTag}', so layer '{layer.name}' uses the group's normal UV sets.", MessageType.Info);
                }
            }
        }

        internal static void DrawScalp(HairCardStage stage, HairGroup group)
        {
            using var serialized = new SerializedObject(stage.Groom);
            var scalp = GroupProperty(serialized, stage, group).FindPropertyRelative("generation").FindPropertyRelative("scalp");
            Field(scalp, "enabled", "Enable scalp shading");
            using (new EditorGUI.DisabledScope(!scalp.FindPropertyRelative("enabled").boolValue))
            {
                Field(scalp, "color", "Scalp shadow color"); Field(scalp, "strength", "Strength"); Field(scalp, "edgeFade", "Hairline fade (m)");
                Field(scalp, "preserveAlpha", "Preserve existing alpha");
            }
            Apply(serialized, stage);
            EditorGUILayout.HelpBox("Colors the existing scalp/body mesh under painted growth. Preview uses an owned mesh copy; source assets are never recolored. Create / Update writes a slot-bound UMA Mesh Modifier. The skin shader must read vertex RGB to display it.", MessageType.Info);
            EditorGUILayout.ObjectField("Mesh Modifier", group.generation.scalp.meshModifier, typeof(UMA.MeshModifier), false);
            if (GUILayout.Button("Create / Update & Apply Scalp Modifier", GUILayout.Height(28f)))
                HairScalpShadingEditor.CreateAndApply(stage, group);
        }
    }
}
