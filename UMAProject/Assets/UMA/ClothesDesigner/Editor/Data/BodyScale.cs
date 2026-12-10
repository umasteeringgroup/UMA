using System.Collections.Generic;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor
{
    /// <summary>
    /// How much larger or smaller than drawn a pattern is cut for a body. A pattern is drawn for a body of one height
    /// (<see cref="ClothesPattern.drawnForHeightCm"/>, 2 m unless changed), and on a body of another height everything
    /// in it is cut in proportion: the pieces, their darts and pleats, the allowances and fixed lengths of its sizes,
    /// where its pieces are placed, its buttons and parts, and the mesh's edge length. So one pattern fits races of
    /// different heights, and the body's own measurements still set the sizes that follow them.
    /// </summary>
    /// <remarks>
    /// The factor is the body's height over the height the pattern is drawn for. A fit can use a height of its own
    /// instead of the pattern's (<see cref="ClothesFit.patternHeightCm"/>). Fabric, the clearance from the body and the
    /// cloth's thickness are real and are not scaled. On the Pattern Canvas everything stays as drawn; the Scene view
    /// and the fit's panels show what is cut for this body.
    /// </remarks>
    public static class BodyScale
    {
        /// <summary>The height new patterns are drawn for (cm), and the one patterns saved before the scale was kept are taken to be drawn for.</summary>
        public const float StandardHeightCm = 200f;
        /// <summary>The smallest and largest factor a pattern is cut at.</summary>
        public const float Min = 0.1f, Max = 10f;

        /// <summary>The body's height for scaling (cm): without clothes worn underneath when that was measured. 0 when not known.</summary>
        public static float HeightOf(BodyLandmarks body)
        {
            if (body == null || !body.valid) return 0f;
            return body.bareHeightCm > 1f ? body.bareHeightCm : body.heightCm;
        }

        /// <summary>The height the pattern counts as drawn for on a fit (cm): the fit's own when it has one. 0 when the pattern is cut as drawn on every body.</summary>
        public static float DrawnFor(ClothesPattern pattern, ClothesFit fit)
        {
            if (fit != null && fit.patternHeightCm > 0f) return fit.patternHeightCm;
            return pattern != null ? Mathf.Max(0f, pattern.drawnForHeightCm) : 0f;
        }

        /// <summary>The factor for a body and a height drawn for: 1 when either is not known.</summary>
        public static float For(float drawnForHeightCm, BodyLandmarks body)
        {
            float height = HeightOf(body);
            if (drawnForHeightCm <= 0f || height <= 1f) return 1f;
            // Rounded, so the same body always gives the same cloth (and a kept drape still matches).
            return Mathf.Clamp(Mathf.Round(height / drawnForHeightCm * 10000f) / 10000f, Min, Max);
        }

        /// <summary>How much larger than drawn a pattern is cut on a body (1 with no body).</summary>
        public static float Factor(ClothesPattern pattern, BodyLandmarks body, ClothesFit fit) => For(DrawnFor(pattern, fit), body);

        /// <summary>A placement with its distances as they are on the body (the placement itself when the factor is 1).</summary>
        public static PiecePlacement Placed(PiecePlacement placement, float scale)
        {
            if (placement == null || Mathf.Approximately(scale, 1f)) return placement;
            PiecePlacement placed = placement.Clone();
            placed.topAboveShoulderCm *= scale;
            placed.distanceCm *= scale;
            placed.acrossCm *= scale;
            placed.endDistanceCm *= scale;
            return placed;
        }

        /// <summary>
        /// Pieces just made at the body's own size (painted or drawn on it) taken to the size the pattern is drawn at,
        /// so they are cut back to the body's size: each is scaled about the group's lower left corner, with its
        /// placement and its map back onto the body.
        /// </summary>
        public static void ToDrawnSize(IList<PatternPiece> pieces, float scale)
        {
            if (pieces == null || pieces.Count == 0 || scale <= 0f || Mathf.Approximately(scale, 1f)) return;
            Vector2 pivot = new Vector2(float.MaxValue, float.MaxValue);
            foreach (PatternPiece piece in pieces)
            {
                if (piece == null || piece.points.Count == 0) continue;
                Rect b = piece.Bounds();
                pivot = Vector2.Min(pivot, b.min);
            }
            if (pivot.x == float.MaxValue) return;
            foreach (PatternPiece piece in pieces)
            {
                if (piece == null) continue;
                PatternScaling.ScalePiece(piece, 1f / scale, pivot, 1f);
            }
        }

        /// <summary>The factor in words, for the panels: what the pattern is drawn for and what it is cut at here.</summary>
        public static string Describe(ClothesPattern pattern, BodyLandmarks body, ClothesFit fit)
        {
            float drawnFor = DrawnFor(pattern, fit);
            if (drawnFor <= 0f) return "Cut as drawn on every body (no height set).";
            float height = HeightOf(body);
            string own = fit != null && fit.patternHeightCm > 0f ? " (this fit's own scale)" : "";
            if (height <= 1f) return "Drawn for a " + Metres(drawnFor) + " m body" + own + ".";
            return "Drawn for a " + Metres(drawnFor) + " m body, cut at " + Percent(For(drawnFor, body)) + " for this one (" + Metres(height) + " m)" + own + ".";
        }

        public static string Metres(float cm) => (cm / 100f).ToString("0.00");

        public static string Percent(float factor) => (factor * 100f).ToString("0.#") + "%";
    }
}
