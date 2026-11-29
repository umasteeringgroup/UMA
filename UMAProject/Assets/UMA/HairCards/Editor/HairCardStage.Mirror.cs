using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UMA.HairCards.Editor
{
    // Mirror for the sculpt brushes (Comb, Grab, Smooth, Length, Width, Clump, Part, Freeze and
    // Erase). Each dab is applied twice: once where the user brushes, then once reflected across
    // the groom's symmetry plane (the same plane flow splines mirror across). Growth painting and
    // Cut keep their own X = 0 mirror settings.
    public sealed partial class HairCardStage
    {
        // Serialized, so it is remembered with the other stage tool options (HairPreferenceCodec).
        [SerializeField] private bool mirrorSculpt;

        // True while SculptAt runs the primary and then the reflected dab.
        [NonSerialized] private bool mirrorDispatching;
        // True only during the reflected dab.
        [NonSerialized] private bool mirrorDabActive;
        // Posed-space reflection used by the current reflected dab, and its inverse.
        [NonSerialized] private Matrix4x4 mirrorDabMatrix = Matrix4x4.identity;
        [NonSerialized] private Matrix4x4 mirrorDabInverse = Matrix4x4.identity;
        // Guides the primary dab changed in this step. The reflected dab skips them, so a guide
        // under both brushes (near the centre line) is never moved twice by one mouse event.
        [NonSerialized] private readonly HashSet<string> mirrorPrimaryGuideIds = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Mirror for the sculpt brushes and Erase, across the groom's symmetry plane.</summary>
        public bool MirrorSculpt
        {
            get => mirrorSculpt;
            set
            {
                if (mirrorSculpt == value) return;
                mirrorSculpt = value;
                actionStatus = mirrorSculpt
                    ? "Brush mirror on. Each stroke also changes the guides on the other side of the groom's symmetry plane."
                    : "Brush mirror off.";
                RepaintAll();
            }
        }

        /// <summary>Tools that use <see cref="MirrorSculpt"/>.</summary>
        internal static bool ToolUsesSculptMirror(HairSceneTool tool) => tool switch
        {
            HairSceneTool.Comb or HairSceneTool.Grab or HairSceneTool.Smooth or HairSceneTool.Length or
                HairSceneTool.Width or HairSceneTool.Clump or HairSceneTool.Part or HairSceneTool.Freeze or
                HairSceneTool.Erase => true,
            _ => false
        };

        internal static bool ToolSupportsMirror(HairSceneTool tool) =>
            tool == HairSceneTool.PaintGrowth || tool == HairSceneTool.Cut || ToolUsesSculptMirror(tool);

        internal bool IsMirrorOn(HairSceneTool tool) =>
            tool == HairSceneTool.PaintGrowth ? mirrorPaintX :
            tool == HairSceneTool.Cut ? mirrorCutX :
            ToolUsesSculptMirror(tool) && mirrorSculpt;

        /// <summary>Toggles the mirror setting that the tool uses. Returns false if the tool has none.</summary>
        internal bool ToggleMirror(HairSceneTool tool)
        {
            if (tool == HairSceneTool.PaintGrowth) MirrorPaintX = !mirrorPaintX;
            else if (tool == HairSceneTool.Cut) MirrorCutX = !mirrorCutX;
            else if (ToolUsesSculptMirror(tool)) MirrorSculpt = !mirrorSculpt;
            else return false;
            return true;
        }

        /// <summary>M shortcut: toggles the active tool's mirror; tools without one keep the old growth-paint toggle.</summary>
        internal void ToggleMirrorForActiveTool()
        {
            if (!ToggleMirror(sceneTool)) MirrorPaintX = !mirrorPaintX;
        }

        internal static string MirrorTooltip(HairSceneTool tool) =>
            tool == HairSceneTool.PaintGrowth ? "Mirror growth painting across the source mesh's local X = 0 plane (M)." :
            tool == HairSceneTool.Cut ? "Mirror slice cuts across the source mesh's local X = 0 plane (M)." :
            tool == HairSceneTool.Erase ? "Mirror: also erase the guides on the other side of the groom's symmetry plane (M)." :
            ToolUsesSculptMirror(tool) ? "Mirror: each brush stroke also shapes the guides on the other side of the groom's symmetry plane (M)." :
            "Mirror is available for Paint Growth, Cut and the grooming brushes.";

        private bool SculptMirrorActive => mirrorSculpt && ToolUsesSculptMirror(sceneTool) && groom != null;

        // Reflection across the groom's symmetry plane, in guide (source) space.
        private Matrix4x4 SymmetryReflection()
        {
            Vector3 n = groom.SymmetryPlaneNormal;
            n = n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.right;
            float d = Vector3.Dot(groom.SymmetryPlanePoint, n);
            Matrix4x4 m = Matrix4x4.identity;
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                    m[row, column] = (row == column ? 1f : 0f) - 2f * n[row] * n[column];
                m[row, 3] = 2f * d * n[row];
            }
            return m;
        }

        /// <summary>
        /// Builds the posed-space mirror for a brush centre. The symmetry plane lives in guide space,
        /// so the centre is taken to guide space through the nearest guide's pose, reflected, and
        /// posed again through the guide nearest the reflected point. With no avatar pose this is a
        /// plain reflection across the plane.
        /// </summary>
        private bool TryGetPosedMirror(Vector3 posedCenter, out Matrix4x4 mirror)
        {
            mirror = Matrix4x4.identity;
            if (groom == null || !float.IsFinite(posedCenter.sqrMagnitude)) return false;
            Matrix4x4 reflection = SymmetryReflection();
            Matrix4x4 toSource = NearestBrushEntry(posedCenter, true)?.PoseToGuide ?? Matrix4x4.identity;
            Vector3 mirroredSource = reflection.MultiplyPoint3x4(toSource.MultiplyPoint3x4(posedCenter));
            Matrix4x4 toPose = NearestBrushEntry(mirroredSource, false)?.GuideToPose ?? Matrix4x4.identity;
            mirror = toPose * reflection * toSource;
            return float.IsFinite(mirror.determinant) && Mathf.Abs(mirror.determinant) > 1e-12f;
        }

        private CurveBrushEntry NearestBrushEntry(Vector3 point, bool posed)
        {
            CurveBrushEntry best = null;
            float bestSquare = float.MaxValue;
            foreach (CurveBrushEntry entry in curveBrushEntries)
            {
                Vector3[] points = posed ? entry.PosedPoints : entry.SourcePoints;
                if (points == null) continue;
                if (posed && entry.PosedBounds.SqrDistance(point) >= bestSquare) continue;
                for (int i = 0; i < points.Length; i++)
                {
                    float square = (points[i] - point).sqrMagnitude;
                    if (square < bestSquare) { bestSquare = square; best = entry; }
                }
            }
            return best;
        }

        /// <summary>
        /// Hook at the top of SculptAt. When the brush mirror applies, runs the primary dab and the
        /// reflected dab (reflected centre, normal and stroke direction) and returns true.
        /// </summary>
        private bool TrySculptMirrored(Vector3 center, Vector3 surfaceNormal, Vector3 strokeDelta)
        {
            if (mirrorDispatching || !SculptMirrorActive || !TryGetPosedMirror(center, out Matrix4x4 mirror)) return false;
            mirrorDispatching = true;
            mirrorPrimaryGuideIds.Clear();
            try
            {
                SculptAt(center, surfaceNormal, strokeDelta);
                BeginMirrorDab(mirror);
                SculptAt(mirror.MultiplyPoint3x4(center), MirrorDirection(surfaceNormal), mirror.MultiplyVector(strokeDelta));
            }
            finally
            {
                EndMirrorDab();
                mirrorDispatching = false;
                mirrorPrimaryGuideIds.Clear();
            }
            return true;
        }

        /// <summary>Erase sweep with the brush mirror: erases the swept capsule and its reflection.</summary>
        private void EraseGuidesMirroredAt(Vector3 start, Vector3 end, Vector3 normal)
        {
            EraseGuidesAt(start, end, normal);
            if (mirrorDispatching || !SculptMirrorActive || !TryGetPosedMirror(end, out Matrix4x4 mirror)) return;
            mirrorDispatching = true;
            try
            {
                BeginMirrorDab(mirror);
                EraseGuidesAt(mirror.MultiplyPoint3x4(start), mirror.MultiplyPoint3x4(end), MirrorDirection(normal));
            }
            finally { EndMirrorDab(); mirrorDispatching = false; }
        }

        private void BeginMirrorDab(Matrix4x4 mirror)
        {
            mirrorDabMatrix = mirror;
            mirrorDabInverse = mirror.inverse;
            mirrorDabActive = true;
        }

        private void EndMirrorDab()
        {
            mirrorDabActive = false;
            mirrorDabMatrix = mirrorDabInverse = Matrix4x4.identity;
        }

        private Vector3 MirrorDirection(Vector3 direction)
        {
            Vector3 mirrored = mirrorDabMatrix.MultiplyVector(direction);
            return mirrored.sqrMagnitude > 1e-12f ? mirrored.normalized : direction;
        }

        /// <summary>
        /// Hook in SculptAt after a guide is found under the brush. The primary dab records the
        /// guide; the reflected dab skips guides the primary dab already reached in this step.
        /// </summary>
        private bool AcceptMirrorDabGuide(HairGuide guide)
        {
            if (!mirrorDispatching || guide == null) return true;
            if (mirrorDabActive) return !mirrorPrimaryGuideIds.Contains(guide.Id);
            mirrorPrimaryGuideIds.Add(guide.Id);
            return true;
        }

        /// <summary>
        /// Hook in IsPosedPointVisible. The reflected dab tests the visibility of the point's
        /// mirror image on the side the user is brushing, so the far side of the head still
        /// mirrors a Visible Hair stroke.
        /// </summary>
        private Vector3 MirrorVisibilityPoint(Vector3 posedPoint) =>
            mirrorDabActive ? mirrorDabInverse.MultiplyPoint3x4(posedPoint) : posedPoint;

        /// <summary>Draws the reflected brush ring for a sculpt brush centred at a posed point.</summary>
        private void DrawMirroredCurveBrushCursor(Vector3 posedCenter, Vector3 worldNormal, float worldRadius, Color color)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint || !SculptMirrorActive ||
                !TryGetPosedMirror(posedCenter, out Matrix4x4 mirror)) return;
            Vector3 mirroredCenter = mirror.MultiplyPoint3x4(posedCenter);
            if ((mirroredCenter - posedCenter).sqrMagnitude <= 1e-12f) return;
            Vector3 posedNormal = mirror.MultiplyVector(StageToSourceDirection(worldNormal));
            Vector3 mirroredWorldNormal = SourceToStageMatrix.MultiplyVector(posedNormal);
            if (mirroredWorldNormal.sqrMagnitude <= 1e-12f) mirroredWorldNormal = worldNormal;
            color.a *= 0.72f;
            DrawBrushCursor(SourceToStagePoint(mirroredCenter), mirroredWorldNormal.normalized, worldRadius, color);
        }
    }
}
