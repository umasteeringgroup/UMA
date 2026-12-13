using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UMA.HairCards.Editor
{
    /// <summary>
    /// "New hairstyle": from painted growth to textured, layered cards in one step.
    /// Scatters guides, drapes them over the head at the chosen length, then applies Layered Cards
    /// in the chosen style. Everything it makes is ordinary groom data (guides and the preset's
    /// stages), so it can be edited afterwards.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    internal static class HairQuickStyle
    {
        internal const string GravityName = "Hairstyle gravity";
        internal const float ShortLength = 0.12f;
        internal const float MinLength = 0.03f, MaxLength = 0.45f;

        // The choices last for the session, so the box shows what was built last.
        internal static HairStrandStyle Style = HairStrandStyle.Straight;
        internal static float LengthCm = 25f;
        internal static bool ReplaceGuides;

        /// <summary>True when the group has somewhere to grow hair from: guides, or painted growth.</summary>
        internal static bool CanBuild(HairGroomAsset groom, HairGroup group, out string reason)
        {
            reason = null;
            if (groom == null || group == null) { reason = "No hair group is selected."; return false; }
            if (group.locked) { reason = "This group is locked."; return false; }
            if (groom.SourceMesh == null) { reason = "The groom has no source mesh."; return false; }
            if (group.guides.Count > 0) return true;
            if (group.FindMap(HairMapKind.GrowthArea) == null)
            { reason = "Paint where hair grows first (Paint Growth), then build a hairstyle."; return false; }
            return true;
        }

        /// <summary>Builds the hairstyle. Returns a one-line result for the status bar; ok is false when nothing was changed.</summary>
        internal static string Build(HairGroomAsset groom, HairGroup group, HairStrandStyle style, float length, bool replaceGuides,
            out bool ok, string resourceFolder = null)
        {
            ok = false;
            if (!CanBuild(groom, group, out string reason)) return reason;
            length = Mathf.Clamp(length, MinLength, MaxLength);
            bool isShort = length < ShortLength;
            int guideCount = group.guides.Count;
            bool newGuides = replaceGuides || guideCount == 0;
            if (newGuides)
            {
                var settings = new HairGuideGenerationSettings
                {
                    guideCount = 110,
                    // Long guides need enough points to bend over the head and hang.
                    pointsPerGuide = Mathf.Clamp(Mathf.RoundToInt(length / 0.022f) + 3, 5, 16),
                    defaultLength = length,
                    minimumRootSpacing = 0.011f,
                    lift = 0.4f,
                    surfaceFlow = 0.35f,
                };
                HairGuideGenerationResult result = HairGuideGenerator.Generate(groom, group, settings);
                if (result.guides.Count == 0)
                    return result.warnings.Count > 0 ? result.warnings[0] : "No guides could be placed. Paint Growth / Density above zero and try again.";
                Undo.RecordObject(groom, "Build Hairstyle");
                guideCount = HairGroomCommands.AddGeneratedGuides(groom, group, result.guides, replaceAll: true);
            }
            else Undo.RecordObject(groom, "Build Hairstyle");

            // Earlier builds settled the guides with a modifier; the guides are now shaped directly.
            group.modifiers.RemoveAll(m => m != null && m.type == HairModifierType.Gravity && m.name == GravityName);
            if (newGuides) { Drape(group.guides, length); groom.EnsureIntegrity(); }

            bool hadAtlas = group.atlas != null;
            HairGenerationEditor.ApplyLayeredPreset(groom, group, resourceFolder, style);
            if (isShort)
            {
                // Short cards stretch the long strips; use the short ones where the atlas has them.
                var ids = new List<string>();
                if (group.atlas != null)
                    foreach (HairAtlasRegion region in group.atlas.regions)
                        if (region != null && System.Array.IndexOf(region.tags, HairSweptAtlasSetup.ShortTag) >= 0) ids.Add(region.Id);
                if (ids.Count > 0) { group.atlasRegionSelection = HairAtlasRegionSelectionMode.Selected; group.atlasRegionIds = ids; }
                // Narrower, shorter-spaced cards so a short cut does not read as flaps.
                group.generation.cards.count = 900; group.generation.cards.minimumSpacing = 0.003f;
                if (group.profile != null) group.profile.Configure(HairCardShape.Ribbon, 0.018f, 0.008f, 7, generateBackfaces: false);
                HairGroomCommands.Commit(groom);
            }
            ok = true;
            return $"Built a {style.ToString().ToLowerInvariant()} hairstyle, {length * 100f:0} cm, from {guideCount:N0} " +
                (newGuides ? "new guides" : "existing guides (their length was kept)") +
                (hadAtlas ? ". The group's atlas was kept." : ".");
        }

        /// <summary>
        /// Shapes guides as hair that leaves the scalp, bends down and hangs, kept just outside a
        /// sphere fitted to the roots (the skull). Front hair is swept to the sides so it does not
        /// fall over the face. Works in source-mesh space with -Y as down.
        /// </summary>
        internal static void Drape(List<HairGuide> guides, float length)
        {
            if (guides == null || guides.Count == 0) return;
            Vector3 centre = Vector3.zero, meanNormal = Vector3.zero; int count = 0;
            foreach (HairGuide guide in guides)
            { if (guide == null) continue; centre += guide.root.CachedLocalPosition; meanNormal += guide.root.CachedLocalNormal.normalized; count++; }
            if (count == 0) return;
            centre /= count;
            // Roots cover only the top and back of the skull, so their centroid sits too high; a few
            // rounds of moving the centre along the residual settles on the skull's own centre.
            float radius = 0f;
            for (int iteration = 0; iteration < 40; iteration++)
            {
                radius = 0f;
                foreach (HairGuide guide in guides) if (guide != null) radius += (guide.root.CachedLocalPosition - centre).magnitude;
                radius /= count;
                Vector3 shift = Vector3.zero;
                foreach (HairGuide guide in guides)
                {
                    if (guide == null) continue;
                    Vector3 offset = guide.root.CachedLocalPosition - centre; float distance = offset.magnitude;
                    if (distance > 1e-6f) shift += offset / distance * (distance - radius);
                }
                centre += shift / count;
            }
            if (radius < 1e-4f) return;
            // More scalp faces backward than forward, so the face is opposite the average root normal.
            Vector3 back = Vector3.ProjectOnPlane(meanNormal, Vector3.up);
            Vector3 forward = back.sqrMagnitude > 1e-6f ? -back.normalized : Vector3.back;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            int steps = Mathf.Clamp(Mathf.RoundToInt(length / 0.025f), 4, 14);
            float segment = length / steps;
            foreach (HairGuide guide in guides)
            {
                if (guide == null) continue;
                Vector3 position = guide.root.CachedLocalPosition, normal = guide.root.CachedLocalNormal.normalized;
                float width = guide.points.Count > 0 ? guide.points[0].width : 0.01f;
                Vector3 fromCentre = position - centre;
                Vector3 direction = (normal * 0.5f + Vector3.down * 0.5f).normalized;
                float front = Mathf.Clamp01(Vector3.Dot(fromCentre, forward) / radius);
                float side = Vector3.Dot(fromCentre, right) >= 0f ? 1f : -1f;
                direction = (direction + (right * side - forward * 0.6f) * (front * 1.2f)).normalized;
                guide.points.Clear();
                guide.points.Add(new HairGuidePoint { position = position, width = width });
                for (int i = 0; i < steps; i++)
                {
                    // Front hair keeps heading round the side of the head for the first part of its
                    // length, so it frames the face instead of hanging in front of it.
                    float tuck = front * Mathf.Clamp01(1f - i / (steps * 0.45f));
                    Vector3 goal = (Vector3.down + (right * side * 1.1f - forward * 0.7f) * tuck).normalized;
                    direction = Vector3.Lerp(direction, goal, 0.3f).normalized;
                    position += direction * segment;
                    // Slightly taller than wide, like a skull; clearance grows down the strand so
                    // outer hair does not cut into the layers under it.
                    Vector3 offset = position - centre; offset.y *= 0.85f;
                    float clearance = radius + 0.006f + 0.01f * (i + 1) / steps;
                    if (offset.magnitude < clearance && position.y > centre.y - radius * 0.7f)
                    { offset = offset.normalized * clearance; offset.y /= 0.85f; position = centre + offset; }
                    guide.points.Add(new HairGuidePoint { position = position, width = width });
                }
            }
        }

        /// <summary>The "New hairstyle" box on a group's Generate Hair branch.</summary>
        internal static void Draw(HairCardStage stage, HairGroomNode node)
        {
            if (stage?.Groom == null || node?.Group == null) return;
            HairGroup group = node.Group;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(new GUIContent("New hairstyle", "Guides, layered cards and strand textures in one step. Everything it makes can be edited afterwards."), EditorStyles.boldLabel);
                bool can = CanBuild(stage.Groom, group, out string reason);
                using (new EditorGUI.DisabledScope(!can || node.Locked))
                {
                    Style = (HairStrandStyle)EditorGUILayout.EnumPopup(new GUIContent("Style", "Straight, wavy or curly. Picks the strand strips and whether the cards wave or curl."), Style);
                    LengthCm = EditorGUILayout.Slider(new GUIContent("Length (cm)", "Hair length from root to tip. Under 12 cm builds a short cut with shorter, narrower cards. Applies to new guides."), LengthCm, MinLength * 100f, MaxLength * 100f);
                    using (new EditorGUI.DisabledScope(group.guides.Count == 0))
                        ReplaceGuides = EditorGUILayout.Toggle(new GUIContent("Replace existing guides", "On: delete this group's guides and scatter new ones at the chosen length. Off: keep your guides and only rebuild the cards."), ReplaceGuides && group.guides.Count > 0);
                    if (GUILayout.Button(new GUIContent("Build Hairstyle…", "Replaces this group's generation settings. Undo restores them.")))
                    {
                        bool replace = ReplaceGuides && group.guides.Count > 0;
                        bool makeGuides = replace || group.guides.Count == 0;
                        string what = (makeGuides ? (replace ? "Delete this group's " + group.guides.Count + " guides and scatter new ones" : "Scatter guides") + " over the painted growth at " + LengthCm.ToString("0") + " cm, drape them over the head, then "
                            : "Keep this group's guides and ") + "replace its generation settings with Layered Cards (" + Style + ").\n\nSculpt passes, textures and assigned materials are preserved. Undo restores everything.";
                        if (EditorUtility.DisplayDialog("Build " + Style + " Hairstyle?", what, "Build", "Cancel"))
                        {
                            string message = Build(stage.Groom, group, Style, LengthCm * 0.01f, replace, out bool ok);
                            if (!ok) EditorUtility.DisplayDialog("Hairstyle Not Built", message, "OK");
                            else stage.SelectNode(HairGroomNodes.Key(HairGroomNodeKind.Children, group.Id));
                            GUIUtility.ExitGUI();
                        }
                    }
                }
                if (!can) EditorGUILayout.HelpBox(reason, MessageType.Info);
            }
            EditorGUILayout.Space(4f);
        }
    }
}
