using System.Collections.Generic;

namespace UMA.HairCards
{
    /// <summary>Starting strip sets: dense, medium, wispy, flyaway and short strips per hair style.</summary>
    public static class HairStrandLibrary
    {
        public const string ShortTag = "short";

        public static HairStrandAtlasSettings Create(HairStrandStyle style)
        {
            var settings = new HairStrandAtlasSettings { width = 1024, height = 2048, padding = 8, supersample = 2, strips = new List<HairStrandStrip>() };
            string dense = HairCardLayer.DenseTag, medium = HairCardLayer.MediumTag, wispy = HairCardLayer.WispyTag;
            settings.strips.Add(Strip("Dense base", new[] { dense }, 1.4f, 1f, 560, 16, .2f, .98f, .93f, .22f, 2.4f, .5f, .05f, .02f, 11));
            settings.strips.Add(Strip("Medium", new[] { medium }, 1.2f, 1f, 340, 12, .45f, .96f, .76f, .32f, 1.9f, .55f, .1f, .04f, 23));
            settings.strips.Add(Strip("Wispy", new[] { wispy, medium }, 1f, 1f, 180, 8, .65f, .88f, .48f, .4f, 1.5f, .7f, .15f, .08f, 37));
            settings.strips.Add(Strip("Flyaway", new[] { wispy }, .7f, 1f, 60, 6, .3f, .75f, .55f, .55f, 1.4f, .75f, .35f, .5f, 41));
            settings.strips.Add(Strip("Short dense", new[] { ShortTag, dense }, 1f, .45f, 340, 12, .3f, .98f, .88f, .25f, 2.2f, .4f, .07f, .03f, 53));
            settings.strips.Add(Strip("Short wispy", new[] { ShortTag, wispy }, 1f, .4f, 120, 8, .65f, .85f, .35f, .45f, 1.4f, .8f, .15f, .08f, 67));
            foreach (HairStrandStrip strip in settings.strips) ApplyStyle(strip, style);
            settings.EnsureIntegrity();
            return settings;
        }

        private static void ApplyStyle(HairStrandStrip strip, HairStrandStyle style)
        {
            // Waves are counted along the strip, so a short strip gets proportionally fewer.
            switch (style)
            {
                case HairStrandStyle.Wavy:
                    strip.waveAmplitude = .11f;
                    strip.waveCount = 3f * strip.lengthFraction;
                    strip.waveVariation = .35f;
                    strip.frizz = System.Math.Min(1f, strip.frizz + .03f);
                    break;
                case HairStrandStyle.Curly:
                    strip.waveAmplitude = .2f;
                    strip.waveCount = 5.5f * strip.lengthFraction;
                    strip.waveVariation = .5f;
                    strip.frizz = System.Math.Min(1f, strip.frizz + .1f);
                    // Curls gather into ringlets, but dense sheets must still close up at the root.
                    bool denseStrip = System.Array.IndexOf(strip.tags, HairCardLayer.DenseTag) >= 0;
                    strip.clumping = System.Math.Min(1f, strip.clumping + (denseStrip ? .05f : .2f));
                    if (denseStrip) { strip.strandCount = (int)(strip.strandCount * 1.25f); strip.thickness *= 1.15f; }
                    strip.tipCoverage = System.Math.Min(1f, strip.tipCoverage + .1f);
                    strip.lengthVariation = System.Math.Min(1f, strip.lengthVariation + .05f);
                    break;
                default:
                    strip.waveAmplitude = 0f;
                    strip.waveCount = 0f;
                    break;
            }
        }

        private static HairStrandStrip Strip(string name, string[] tags, float widthWeight, float lengthFraction, int strands,
            int clumps, float clumping, float rootCoverage, float tipCoverage, float lengthVariation, float thickness,
            float tipThinning, float frizz, float flyaways, int seed)
        {
            return new HairStrandStrip
            {
                name = name, tags = tags, widthWeight = widthWeight, lengthFraction = lengthFraction,
                strandCount = strands, clumpCount = clumps, clumping = clumping, rootCoverage = rootCoverage,
                tipCoverage = tipCoverage, lengthVariation = lengthVariation, thickness = thickness,
                tipThinning = tipThinning, frizz = frizz, flyaways = flyaways, seed = seed,
            };
        }
    }
}
