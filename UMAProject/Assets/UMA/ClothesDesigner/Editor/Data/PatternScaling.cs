using System.Collections.Generic;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor
{
    /// <summary>
    /// Makes a whole pattern larger or smaller as drawn (Overall Scale): for a pattern drawn at the wrong size, or one
    /// wanted a little larger or smaller on every body. Everything measured in the pattern's own lengths is scaled
    /// together, so the pattern stays the same pattern: seams still match, sizes keep their proportions, buttons and
    /// trims keep their place and their size on the cloth, and the texture layout does not move.
    /// </summary>
    public static class PatternScaling
    {
        /// <summary>The smallest and largest factor one step may scale by.</summary>
        public const float MinFactor = 0.05f, MaxFactor = 20f;

        /// <summary>
        /// Scales the pattern by <paramref name="factor"/> about the canvas origin, with what the fit keeps in the
        /// pattern's lengths (its own allowances and placements, pins and Fit Brush paint). The caller records Undo for
        /// both first and builds the cloth again after. A kept drape no longer matches. Returns false for a factor of 1
        /// or one out of range.
        /// </summary>
        public static bool Scale(ClothesPattern pattern, ClothesFit fit, float factor)
        {
            if (pattern == null || !(factor >= MinFactor) || factor > MaxFactor || Mathf.Approximately(factor, 1f)) return false;
            float aspect = Mathf.Max(0.05f, pattern.uvLayout != null ? pattern.uvLayout.aspect : 1f);
            foreach (PatternPiece piece in pattern.pieces) if (piece != null) ScalePiece(piece, factor, Vector2.zero, aspect);
            foreach (PatternTack tack in pattern.tacks)
            {
                if (tack == null) continue;
                tack.a *= factor;
                tack.b *= factor;
                tack.buttonDiameterMm *= factor;
            }
            foreach (PatternPart part in pattern.parts)
            {
                if (part == null) continue;
                part.position *= factor;
                part.sizeMm *= factor;
                part.heightMm *= factor;
            }
            foreach (PatternTrim trim in pattern.trims)
            {
                if (trim == null) continue;
                trim.widthCm *= factor;
                trim.insetCm *= factor;
            }
            foreach (PieceLook look in pattern.looks) if (look != null) look.repeatCm *= factor;
            foreach (PatternSeam seam in pattern.seams) if (seam != null) seam.topstitchOffsetMm *= factor;
            foreach (PatternDimension size in pattern.dimensions)
            {
                if (size == null) continue;
                size.fixedCm *= factor;
                size.allowanceCm *= factor;
                size.lineY *= factor;
            }
            pattern.referenceOrigin *= factor;
            pattern.referenceHeightCm = Mathf.Max(1f, pattern.referenceHeightCm * factor);
            if (fit == null) return true;
            foreach (AllowanceOverride own in fit.allowances) if (own != null) own.allowanceCm *= factor;
            foreach (PlacementOverride own in fit.placements) if (own != null && own.placement != null) ScalePlacement(own.placement, factor);
            foreach (ClothPin pin in fit.pins) if (pin != null) pin.flatPosition *= factor;
            foreach (FitPaintPoint paint in fit.paint)
            {
                if (paint == null) continue;
                paint.flatPosition *= factor;
                paint.spacingCm *= factor;
            }
            return true;
        }

        /// <summary>
        /// Scales one piece evenly about a point of the canvas: its outline, curves, lines, darts, pleats, thickness,
        /// placement and its map onto the body. Its place in the texture stays where it is (<paramref name="uvAspect"/>
        /// is the texture's width over its height).
        /// </summary>
        public static void ScalePiece(PatternPiece piece, float factor, Vector2 pivot, float uvAspect)
        {
            if (piece == null || factor <= 0f || Mathf.Approximately(factor, 1f)) return;
            Vector2 At(Vector2 p) => pivot + (p - pivot) * factor;
            foreach (PatternPoint p in piece.points) if (p != null) p.position = At(p.position);
            foreach (PatternEdge e in piece.edges)
            {
                if (e == null) continue;
                e.handleA *= factor;
                e.handleB *= factor;
            }
            foreach (PatternLine line in piece.lines)
            {
                if (line == null) continue;
                for (int i = 0; i < line.points.Count; i++) line.points[i] = At(line.points[i]);
            }
            foreach (PatternDart dart in piece.darts)
            {
                if (dart == null) continue;
                dart.widthCm *= factor;
                dart.curveCm *= factor;
                dart.tip = At(dart.tip);
                dart.tip2 = At(dart.tip2);
            }
            foreach (PatternPleat pleat in piece.pleats)
            {
                if (pleat == null) continue;
                pleat.depthCm *= factor;
                pleat.boxWidthCm *= factor;
                pleat.stitchedCm *= factor;
                pleat.lengthCm *= factor;
            }
            piece.thicknessMm *= factor;
            if (piece.placement != null) ScalePlacement(piece.placement, factor);
            BodyLayout layout = piece.bodyLayout;
            if (layout != null && layout.flat != null)
            {
                layout.anchor = At(layout.anchor);
                for (int i = 0; i < layout.flat.Length; i++) layout.flat[i] = At(layout.flat[i]);
            }
            UvIsland island = piece.uvIsland;
            if (island != null)
            {
                // The same texels for the same cloth: fewer UV units a centimetre, and the origin moved to match.
                float scaleBefore = island.scale;
                island.scale /= factor;
                Vector2 moved = pivot * (1f - factor);
                float r = island.rotation * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
                Vector2 q = new Vector2(c * moved.x - s * moved.y, s * moved.x + c * moved.y);
                island.offset -= new Vector2(q.x * island.scale, q.y * island.scale * uvAspect);
                // A mirror's point x maps to (sum - x) on its original, both scaled about the same point.
                island.mirrorSumX = island.mirrorSumX * factor + 2f * pivot.x * (1f - factor);
                island.mirrorDy *= factor;
                if (scaleBefore == 0f) island.scale = 0f;
            }
        }

        private static void ScalePlacement(PiecePlacement placement, float factor)
        {
            placement.topAboveShoulderCm *= factor;
            placement.distanceCm *= factor;
            placement.acrossCm *= factor;
            placement.endDistanceCm *= factor;
        }
    }
}
