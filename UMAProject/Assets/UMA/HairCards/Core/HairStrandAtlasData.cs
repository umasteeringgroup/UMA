using System;
using System.Collections.Generic;
using UnityEngine;

namespace UMA.HairCards
{
    public enum HairStrandStyle { Straight, Wavy, Curly }

    /// <summary>One strip of drawn strands in a baked strand atlas. Roots are at the top of the strip.</summary>
    [Serializable]
    public sealed class HairStrandStrip
    {
        public string name = "Strip";
        [Tooltip("Tags copied to the atlas UV set. Card layers pick strips by tag (dense, medium, wispy).")]
        public string[] tags = Array.Empty<string>();
        [Tooltip("Relative width of this strip in the atlas.")]
        [Range(0.1f, 4f)] public float widthWeight = 1f;
        [Tooltip("Strip length as a fraction of the atlas height. Short strips share a column.")]
        [Range(0.1f, 1f)] public float lengthFraction = 1f;
        [Min(1)] public int strandCount = 120;
        [Min(1)] public int clumpCount = 8;
        [Tooltip("How strongly strands gather into their clump toward the tip.")]
        [Range(0f, 1f)] public float clumping = 0.5f;
        [Tooltip("Fraction of the strip width the roots cover.")]
        [Range(0.05f, 1f)] public float rootCoverage = 0.95f;
        [Tooltip("Fraction of the strip width the tips cover. Lower values taper the whole strip.")]
        [Range(0.02f, 1f)] public float tipCoverage = 0.6f;
        [Tooltip("Strands end early by up to this fraction of the strip length.")]
        [Range(0f, 1f)] public float lengthVariation = 0.25f;
        [Tooltip("Strand width in pixels at a 1024 pixel wide atlas. Scales with the atlas width.")]
        [Range(0.3f, 8f)] public float thickness = 1.6f;
        [Tooltip("How much each strand thins toward its tip.")]
        [Range(0f, 1f)] public float tipThinning = 0.7f;
        [Tooltip("Small random wobble per strand.")]
        [Range(0f, 1f)] public float frizz = 0.1f;
        [Tooltip("Wave size as a fraction of the strip width. 0 is straight.")]
        [Range(0f, 0.5f)] public float waveAmplitude;
        [Tooltip("Number of waves along the strip.")]
        [Range(0f, 12f)] public float waveCount;
        [Tooltip("How much wave phase and size differ between clumps.")]
        [Range(0f, 1f)] public float waveVariation = 0.3f;
        [Tooltip("Fraction of strands that leave their clump.")]
        [Range(0f, 1f)] public float flyaways = 0.05f;
        public int seed = 1;

        public void EnsureIntegrity()
        {
            if (string.IsNullOrWhiteSpace(name)) name = "Strip";
            tags ??= Array.Empty<string>();
            widthWeight = Mathf.Clamp(widthWeight, 0.1f, 4f);
            lengthFraction = Mathf.Clamp(lengthFraction, 0.1f, 1f);
            strandCount = Mathf.Max(1, strandCount);
            clumpCount = Mathf.Clamp(clumpCount, 1, strandCount);
            thickness = Mathf.Clamp(thickness, 0.3f, 8f);
        }
    }

    [Serializable]
    public sealed class HairStrandAtlasSettings
    {
        [Min(64)] public int width = 1024;
        [Min(64)] public int height = 2048;
        [Tooltip("Empty pixels around each strip, so neighbouring strips do not bleed at lower mip levels.")]
        [Range(0, 64)] public int padding = 8;
        [Tooltip("Samples per pixel edge used for smooth strand edges.")]
        [Range(1, 4)] public int supersample = 2;
        public List<HairStrandStrip> strips = new List<HairStrandStrip>();

        public void EnsureIntegrity()
        {
            width = Mathf.Clamp(width, 64, 4096); height = Mathf.Clamp(height, 64, 4096);
            padding = Mathf.Clamp(padding, 0, 64); supersample = Mathf.Clamp(supersample, 1, 4);
            strips ??= new List<HairStrandStrip>();
            for (int i = 0; i < strips.Count; i++) (strips[i] ??= new HairStrandStrip()).EnsureIntegrity();
        }
    }

    /// <summary>Pixel data of one bake. Arrays are width*height, row 0 at the bottom (Texture2D order).</summary>
    public sealed class HairStrandAtlasBake
    {
        public int width, height;
        /// <summary>RGB = grey strand shade (deeper strands darker; the hair shader reads R as depth), A = coverage.</summary>
        public Color32[] albedo;
        /// <summary>Tangent-space normal, RGB = xyz * 0.5 + 0.5, +Y toward the top of the image.</summary>
        public Color32[] normal;
        /// <summary>R = ambient occlusion (white = open), G = depth (white = front), B unused.</summary>
        public Color32[] occlusion;
        /// <summary>R = root (255) to tip (0), G = per-strand random ID.</summary>
        public Color32[] strandId;
        /// <summary>RG = strand direction root-to-tip in card UV space * 0.5 + 0.5; (0.5,1) is straight along the card.</summary>
        public Color32[] flow;
        /// <summary>UV rectangle of each strip, in the order of the settings' strips.</summary>
        public Rect[] stripRects;
    }
}
