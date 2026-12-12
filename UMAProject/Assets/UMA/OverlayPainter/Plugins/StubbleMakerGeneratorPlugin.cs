using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace UMA.TexturePaint.Examples
{
    /// <summary>
    /// Generates a transparent skin overlay containing downward-growing, tapered stubble and
    /// optional irritation details. Every output uses authored coverage as alpha, so no base skin
    /// is baked into the layer.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public sealed class StubbleMakerGeneratorPlugin : ScriptableObject,
        ITexturePaintGeneratorV2, ITexturePaintDynamicChannelUsageV2, ITexturePaintDynamicMeshMapUsageV2
    {
        private static readonly TexturePaintPluginDescriptor descriptor =
            StubbleMakerGeneratorEngine.CreateDescriptor();

        public TexturePaintPluginDescriptor Descriptor => descriptor;

        public TexturePaintChannelMask ResolveReadChannels(
            TexturePaintPluginParameterSet parameters) => TexturePaintChannelMask.None;

        public TexturePaintMeshMapMask ResolveMeshMaps(TexturePaintPluginParameterSet parameters) =>
            (parameters?.Integer("directionSpace", 0) ?? 0) == 1
                ? TexturePaintMeshMapMask.None : descriptor.requiredMeshMaps;

        public Task ExecuteAsync(TexturePaintCommandContextV2 context) =>
            StubbleMakerGeneratorEngine.ExecuteAsync(context);
    }

    internal static partial class StubbleMakerGeneratorEngine
    {
        private const int RowsPerTile = 128;
        private const string ControlMask = "controlMask";
        private const TexturePaintChannelMask OutputChannels =
            TexturePaintChannelMask.Albedo | TexturePaintChannelMask.Roughness |
            TexturePaintChannelMask.NormalControl | TexturePaintChannelMask.SkinColorMask |
            TexturePaintChannelMask.DetailMask;

        public static TexturePaintPluginDescriptor CreateDescriptor() =>
            new TexturePaintPluginDescriptor
            {
                id = "com.uma.texturepaint.stubble-maker",
                displayName = "Skin — Stubble Maker",
                description = "Creates a transparent overlay of tapered hair stubble growing " +
                              "downward, with controllable length, width, color, placement and " +
                              "deterministic position/direction variation. Optional rash, pimples " +
                              "and pigment spots add coordinated skin shading and relief.",
                pluginVersion = "2.0.0",
                capabilities = TexturePaintPluginCapability.Generator |
                               TexturePaintPluginCapability.ReadsMeshMaps |
                               TexturePaintPluginCapability.LongRunning,
                declaredChannels = OutputChannels,
                // Material channels are write-only; World Down requests geometry separately.
                readChannels = TexturePaintChannelMask.All,
                channelSnapshotMaximumResolution = 4096,
                requiredMeshMaps = TexturePaintMeshMapMask.WorldPosition |
                                   TexturePaintMeshMapMask.WorldNormal | TexturePaintMeshMapMask.SurfaceId,
                parameters = Parameters(),
                migrateParameters = MigrateParameters
            };

        private static bool MigrateParameters(TexturePaintPluginParameterSet parameters)
        {
            if (parameters.Get("renderModel") != null || parameters.Get("hairLength") == null) return false;
            // A restored pre-2.0 profile keeps its authored appearance. Fresh parameter sets
            // use Natural through ResetToDefaults; artists can opt old layers into it.
            parameters.Get("renderModel", true).number = 0;
            return true;
        }

        public static Task ExecuteAsync(TexturePaintCommandContextV2 context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            var settings = new Settings(context.parameters);
            TexturePaintReadOnlyParameterTexture mask = context.GetTextureParameter(ControlMask);
            return Task.Run(() => Execute(context, settings, mask), context.cancellationToken);
        }

        private static void Execute(TexturePaintCommandContextV2 context, Settings settings,
            TexturePaintReadOnlyParameterTexture mask)
        {
            int surfaceCount = Math.Max(1, context.source.surfaceIds.Count);
            for (int surfaceIndex = 0; surfaceIndex < context.source.surfaceIds.Count; surfaceIndex++)
            {
                context.cancellationToken.ThrowIfCancellationRequested();
                string surfaceId = context.source.surfaceIds[surfaceIndex];
                List<OutputTarget> targets = OutputTarget.Find(context.source, surfaceId);
                if (targets.Count == 0) continue;

                var groups = new Dictionary<long, List<OutputTarget>>();
                for (int i = 0; i < targets.Count; i++)
                {
                    OutputTarget target = targets[i];
                    long key = ((long)target.width << 32) | (uint)target.height;
                    if (!groups.TryGetValue(key, out List<OutputTarget> group))
                        groups.Add(key, group = new List<OutputTarget>());
                    group.Add(target);
                }

                // One groom per surface, shared by every channel and sampling resolution.
                NaturalHairField naturalHair = settings.renderModel == 1
                    ? new NaturalHairField(settings, context, surfaceId, targets[0].width, targets[0].height) : null;
                foreach (List<OutputTarget> group in groups.Values)
                {
                    int width = group[0].width;
                    int height = group[0].height;
                    TexturePaintChannelMask channels = TexturePaintChannelMask.None;
                    for (int i = 0; i < group.Count; i++)
                        channels |= TexturePaintExportTemplate.ToMask(group[i].channel);

                    WorldHairField worldHair = naturalHair != null || settings.directionSpace == 1 ? null
                        : new WorldHairField(settings, context, surfaceId, width, height);
                    for (int y0 = 0; y0 < height; y0 += RowsPerTile)
                    {
                        context.cancellationToken.ThrowIfCancellationRequested();
                        int rows = Math.Min(RowsPerTile, height - y0);
                        OutputBuffers output = Generate(settings, mask, width, height, y0, rows,
                            channels, context, worldHair, naturalHair);
                        if (output.any)
                            for (int i = 0; i < group.Count; i++)
                                Write(context, surfaceId, group[i], y0, rows, output);
                        context.progress?.Report((surfaceIndex + (y0 + rows) / (float)height) /
                                                 surfaceCount);
                    }
                }
            }
            context.progress?.Report(1f);
        }

        private static OutputBuffers Generate(Settings s,
            TexturePaintReadOnlyParameterTexture mask, int width, int height, int y0, int rows,
            TexturePaintChannelMask channels, TexturePaintCommandContextV2 context, WorldHairField worldHair,
            NaturalHairField naturalHair)
        {
            var output = new OutputBuffers(width * rows, channels, s.renderModel == 1);
            Parallel.For(0, rows, new ParallelOptions
            {
                CancellationToken = context.cancellationToken
            }, localY =>
            {
                int y = y0 + localY;
                float v = (y + 0.5f) / height;
                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    float placement = PlacementCoverage(s, u, v,
                        naturalHair != null ? naturalHair.width : width, naturalHair != null ? naturalHair.height : height);
                    if (placement <= 0f) continue;
                    if (mask != null)
                    {
                        Color sample = mask.GetPixelBilinear(u, v);
                        placement *= Mathf.Clamp01(Luminance(sample) * sample.a);
                    }
                    placement *= s.overallAmount;
                    if (placement <= 0.0001f) continue;

                    Vector2 pixel = new Vector2(x + 0.5f, y + 0.5f);
                    if (naturalHair != null) pixel = new Vector2(u * naturalHair.width, v * naturalHair.height);
                    HairSample hair = naturalHair != null ? naturalHair.Sample(s, pixel,
                        Mathf.Max(naturalHair.width / (float)width, naturalHair.height / (float)height))
                        : worldHair != null ? worldHair.Sample(s, pixel) : SampleHair(s, pixel);
                    SkinSample skin = SampleSkin(s, pixel);
                    GeneratedPixel generated = Combine(s, hair, skin, placement);
                    if (!generated.Any) continue;
                    output.Set(localY * width + x, generated);
                }
            });
            return output;
        }

        private static HairSample SampleHair(Settings s, Vector2 pixel)
        {
            if (s.density <= 0f) return default;
            float angle = s.directionDegrees * Mathf.Deg2Rad;
            Vector2 down = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
            Vector2 across = new Vector2(-down.y, down.x);
            float acrossPosition = Vector2.Dot(pixel, across);
            float alongPosition = Vector2.Dot(pixel, down);
            float profileLength = s.profile == 1 ? 0.55f : 1f;
            float profileWidth = s.profile == 1 ? 0.8f : 1f;
            float profileDensity = s.profile == 1
                ? Mathf.Clamp01(s.density + 0.15f) : s.density;
            float baseLength = s.hairLength * profileLength;
            float baseWidth = s.hairWidth * profileWidth;
            float acrossSpacing = Mathf.Max(baseWidth * 2.5f,
                Mathf.Lerp(20f, 3f, profileDensity));
            float alongSpacing = Mathf.Max(baseLength * 1.15f,
                Mathf.Lerp(28f, 5f, profileDensity));
            int baseX = Mathf.FloorToInt(acrossPosition / acrossSpacing);
            int baseY = Mathf.FloorToInt(alongPosition / alongSpacing);
            HairSample best = default;

            float rootRadius = RootRadius(s);
            float reach = baseLength * (1f + s.lengthVariation) + rootRadius +
                baseWidth * (1f + s.widthVariation) + s.shadowSpread + Mathf.Abs(s.shadowOffset);
            int reachX = Mathf.Max(1, Mathf.CeilToInt((reach + s.randomPositionX) / acrossSpacing));
            int reachY = Mathf.Max(2, Mathf.CeilToInt((reach + s.randomPositionY) / alongSpacing));
            for (int cy = baseY - reachY; cy <= baseY + reachY; cy++)
            for (int cx = baseX - reachX; cx <= baseX + reachX; cx++)
            {
                float existence = Hash(cx, cy, s.seed + 3);
                if (existence > profileDensity) continue;
                float rx = SignedHash(cx, cy, s.seed + 11) * s.randomPositionX;
                float ry = SignedHash(cx, cy, s.seed + 17) * s.randomPositionY;
                Vector2 root = across * ((cx + 0.5f) * acrossSpacing + rx) +
                               down * ((cy + 0.5f) * alongSpacing + ry);
                float strandAngle = SignedHash(cx, cy, s.seed + 23) *
                                    s.directionVariation * (s.profile == 1 ? 0.65f : 1f) *
                                    Mathf.Deg2Rad;
                Vector2 strandDown = Rotate(down, strandAngle);
                float length = Mathf.Max(0.5f, baseLength *
                    (1f + SignedHash(cx, cy, s.seed + 31) * s.lengthVariation));
                float width = Mathf.Max(0.2f, baseWidth *
                    (1f + SignedHash(cx, cy, s.seed + 37) * s.widthVariation));
                float bend = SignedHash(cx, cy, s.seed + 43) * s.curvature *
                             (s.profile == 1 ? 0.6f : 1f) * length;
                float colorVariation = SignedHash(cx, cy, s.seed + 53) * s.hairColorVariation;
                AccumulateHair(s, pixel, root, down, strandDown, length, width, bend,
                    colorVariation, PimpleAtRoot(s, cx, cy, acrossSpacing * alongSpacing), ref best);
            }
            return best;
        }

        private static void AccumulateHair(Settings s, Vector2 pixel, Vector2 root,
            Vector2 down, Vector2 strandDown, float length, float width, float bend,
            float colorVariation, bool pimple, ref HairSample best)
        {
            Vector2 strandAcross = new Vector2(-strandDown.y, strandDown.x);
            Vector2 p0 = root;
            Vector2 p1 = root + strandDown * (length * 0.5f) + strandAcross * bend;
            Vector2 p2 = root + strandDown * length;

            SegmentDistance(pixel, p0, p1, out float d0, out float t0);
            SegmentDistance(pixel, p1, p2, out float d1, out float t1);
            float distance;
            float along;
            if (d0 <= d1) { distance = d0; along = t0 * 0.5f; }
            else { distance = d1; along = 0.5f + t1 * 0.5f; }
            float radius = width * 0.5f * Mathf.Lerp(1f, 0.12f,
                Mathf.Pow(along, s.taper));
            float coverage = 1f - SmoothStep(Mathf.Max(0f, radius - 0.75f),
                radius + 0.75f, distance);
            coverage *= SmoothStep(1f, 0.72f, along);
            float shadowDistance = Vector2.Distance(pixel - down * s.shadowOffset, root +
                strandDown * Mathf.Clamp(Vector2.Dot(pixel - root, strandDown), 0f, length));
            float shadow = 1f - SmoothStep(radius + s.shadowSpread * 0.35f,
                radius + s.shadowSpread, shadowDistance);
            shadow *= SmoothStep(1f, 0.72f, along) * s.shadowAmount;
            float follicle = (1f - SmoothStep(s.rednessRadius * 0.25f,
                s.rednessRadius, Vector2.Distance(pixel, root))) * s.rednessAmount;
            best.shadow = Mathf.Max(best.shadow, shadow);
            best.redness = Mathf.Max(best.redness, follicle);
            float rootDistance = Vector2.Distance(pixel, root);
            if (pimple)
            {
                float core = Mathf.Clamp01(1f - rootDistance / s.pimpleSize);
                best.pimpleCore = Mathf.Max(best.pimpleCore, core);
                best.pimple = Mathf.Max(best.pimple, 1f - SmoothStep(.75f, 1f, rootDistance / s.pimpleSize));
            }
            else if (s.follicleDepth > 0f)
                best.follicle = Mathf.Max(best.follicle,
                    1f - SmoothStep(0f, 1f, rootDistance / s.follicleRadius));

            // Rounded cross-section, tapered toward the tip. Store displacement, not gray,
            // and keep it independent of the winning albedo strand at overlaps.
            float crossSection = Mathf.Sqrt(Mathf.Clamp01(1f - Mathf.Pow(distance / Mathf.Max(.5f, radius), 2f)));
            float tip = Mathf.Lerp(1f, .12f, Mathf.Pow(along, s.taper)) * SmoothStep(1f, .72f, along);
            best.height = Mathf.Max(best.height, s.hairHeight * crossSection * tip * s.hairOpacity);
            if (coverage * s.hairOpacity <= best.coverage) return;

            best.coverage = coverage * s.hairOpacity;
            best.color = AddRgb(s.hairColor, colorVariation);

        }

        private static float RootRadius(Settings s) => Mathf.Max(
            s.rednessAmount > 0f ? s.rednessRadius : 0f,
            Mathf.Max(s.follicleDepth > 0f ? s.follicleRadius : 0f,
                s.pimpleAmount > 0f ? s.pimpleSize : 0f));

        private static bool PimpleAtRoot(Settings s, int cx, int cy, float cellArea) =>
            s.pimpleAmount > 0f && Hash(cx, cy, s.seed + 211) <
            s.pimpleAmount * Mathf.Min(1f, cellArea / (s.pimpleSpacing * s.pimpleSpacing));

        private static SkinSample SampleSkin(Settings s, Vector2 pixel)
        {
            var sample = new SkinSample();
            if (s.rashAmount > 0f)
            {
                float broad = ValueNoise(pixel / Math.Max(1f, s.rashScale), s.seed + 101);
                float fine = ValueNoise(pixel / Math.Max(1f, s.rashScale * 0.28f), s.seed + 107);
                sample.rash = SmoothStep(1f - s.rashAmount, 1f,
                    broad * 0.72f + fine * 0.28f) * s.rashOpacity;
            }
            if (s.spotAmount > 0f)
                sample.spot = SpotField(pixel, s.spotSpacing, s.spotSize,
                    s.spotAmount, s.seed + 307, out sample.spotCore);
            return sample;
        }

        private static GeneratedPixel Combine(Settings s, HairSample hair, SkinSample skin,
            float placement)
        {
            float skinAlpha = Mathf.Clamp01(Mathf.Max(Mathf.Max(skin.rash, hair.redness),
                Mathf.Max(hair.pimple, skin.spot)));
            Color skinColor = Color.clear;
            float weights = 0f;
            Accumulate(ref skinColor, ref weights, s.rashColor, skin.rash);
            Accumulate(ref skinColor, ref weights, s.rednessColor, hair.redness);
            Color pimpleColor = Color.Lerp(s.pimpleColor, s.pimpleCenterColor,
                SmoothStep(.65f, .95f, hair.pimpleCore));
            Accumulate(ref skinColor, ref weights, pimpleColor, hair.pimple);
            Accumulate(ref skinColor, ref weights, s.spotColor, skin.spot);
            if (weights > 0f) skinColor /= weights;

            float hairAlpha = Mathf.Clamp01(hair.coverage);
            Color albedo = AlphaOver(WithAlpha(skinColor, skinAlpha),
                WithAlpha(s.shadowColor, hair.shadow));
            albedo = AlphaOver(albedo,
                WithAlpha(hair.color, hairAlpha));
            albedo.a *= placement;

            float relief = hair.height + hair.pimpleCore * s.pimpleHeight +
                skin.spotCore * s.spotHeight - hair.follicle * s.follicleDepth;
            float normalCoverage = Mathf.Max(s.hairHeight > 0f ? hairAlpha : 0f,
                Mathf.Max(s.pimpleHeight > 0f ? hair.pimple : 0f,
                    Mathf.Max(s.spotHeight > 0f ? skin.spot : 0f, hair.follicle)));
            // Feature profiles already include their coverage. Apply alpha once around neutral
            // height, preserving signed sub-byte relief through the float tile upload.
            float normal = normalCoverage > .00001f ? Mathf.Clamp01(.5f + relief / normalCoverage) : .5f;
            float normalAlpha = normalCoverage * placement;
            float roughness = Mathf.Lerp(s.skinRoughness,
                s.hairRoughness, hairAlpha);
            roughness = Mathf.Lerp(roughness, s.rashRoughness, skin.rash);
            float materialAlpha = Mathf.Clamp01(Mathf.Max(Mathf.Max(hairAlpha, hair.shadow),
                skinAlpha)) * placement;
            if (s.renderModel == 1)
            {
                // Straight data: the compositor supplies coverage once. Shadows belong only
                // to Albedo and must not roughen otherwise untouched skin.
                float total = hairAlpha + skinAlpha * (1f - hairAlpha);
                roughness = total > .00001f
                    ? (hair.roughness * hairAlpha + Mathf.Lerp(s.skinRoughness, s.rashRoughness, skin.rash)
                        * skinAlpha * (1f - hairAlpha)) / total : s.skinRoughness;
                materialAlpha = total * placement;
            }
            float skinMaskAlpha = skinAlpha * s.skinMaskStrength * placement;
            float detail = Mathf.Clamp01(Mathf.Max(hairAlpha,
                Mathf.Max(hair.pimple, skin.spot)));

            return new GeneratedPixel
            {
                albedo = albedo,
                roughness = Scalar(roughness, materialAlpha),
                normalControl = Scalar(normal, normalAlpha),
                skinColorMask = WithAlpha(skinColor, skinMaskAlpha),
                detailMask = Scalar(s.renderModel == 1 ? 1f : detail, detail * placement)
            };
        }

        private static float PlacementCoverage(Settings s, float u, float v, int width, int height)
        {
            // Keep Rectangle (0) and Ellipse (1) stable for existing saved layers.
            // Full coverage is still restricted by the control mask and host/layer masks.
            if (s.placementShape == 2) return 1f;

            Vector2 delta = new Vector2((u - s.placementX) * width,
                (v - s.placementY) * height);
            delta = Rotate(delta, -s.placementRotation * Mathf.Deg2Rad);
            float halfWidth = s.placementWidth * width * 0.5f;
            float halfHeight = s.placementHeight * height * 0.5f;
            float distance;
            if (s.placementShape == 1)
            {
                float normalized = Mathf.Sqrt(delta.x * delta.x / Math.Max(1f, halfWidth * halfWidth) +
                                              delta.y * delta.y / Math.Max(1f, halfHeight * halfHeight));
                distance = (1f - normalized) * Math.Min(halfWidth, halfHeight);
            }
            else
                distance = Math.Min(halfWidth - Math.Abs(delta.x), halfHeight - Math.Abs(delta.y));
            if (distance <= 0f) return 0f;
            return s.edgeFeather <= 0f ? 1f : SmoothStep(0f, s.edgeFeather, distance);
        }

        private static float SpotField(Vector2 pixel, float spacing, float radius, float amount,
            int seed, out float core)
        {
            spacing = Mathf.Max(1f, spacing);
            int bx = Mathf.FloorToInt(pixel.x / spacing);
            int by = Mathf.FloorToInt(pixel.y / spacing);
            float best = 0f;
            core = 0f;
            for (int y = by - 1; y <= by + 1; y++)
            for (int x = bx - 1; x <= bx + 1; x++)
            {
                if (Hash(x, y, seed) > amount) continue;
                Vector2 center = new Vector2((x + 0.15f + Hash(x, y, seed + 7) * 0.7f) * spacing,
                    (y + 0.15f + Hash(x, y, seed + 13) * 0.7f) * spacing);
                float variedRadius = radius * Mathf.Lerp(0.65f, 1.35f, Hash(x, y, seed + 19));
                float normalized = Vector2.Distance(pixel, center) / Math.Max(0.25f, variedRadius);
                float coverage = 1f - SmoothStep(0.55f, 1f, normalized);
                if (coverage <= best) continue;
                best = coverage;
                core = Mathf.Clamp01(1f - normalized);
            }
            return best;
        }

        private static void SegmentDistance(Vector2 point, Vector2 a, Vector2 b,
            out float distance, out float t)
        {
            Vector2 segment = b - a;
            float lengthSquared = segment.sqrMagnitude;
            t = lengthSquared > 0.0001f
                ? Mathf.Clamp01(Vector2.Dot(point - a, segment) / lengthSquared) : 0f;
            distance = Vector2.Distance(point, a + segment * t);
        }

        private static void Write(TexturePaintCommandContextV2 context, string surfaceId,
            OutputTarget target, int y0, int rows, OutputBuffers output)
        {
            if (target.channel == TexturePaintChannel.NormalControl)
            {
                context.WriteTile(surfaceId, target.channel,
                    new RectInt(0, y0, target.width, rows), output.normalControl,
                    TexturePaintPluginColorSpace.Data, TexturePaintPluginBlend.Replace, 1f);
                return;
            }
            Color32[] pixels = output.For(target.channel);
            if (pixels == null) return;
            TexturePaintPluginColorSpace colorSpace = TexturePaintChannelUtility.IsColor(target.channel)
                ? TexturePaintPluginColorSpace.Linear : TexturePaintPluginColorSpace.Data;
            if (target.channel == TexturePaintChannel.Albedo && output.encodedAlbedo)
                colorSpace = TexturePaintPluginColorSpace.SRGB;
            context.WriteTileCompactOwned(surfaceId, target.channel,
                new RectInt(0, y0, target.width, rows), pixels, colorSpace,
                TexturePaintPluginBlend.Replace, 1f);
        }

        private static List<TexturePaintPluginParameterDefinition> Parameters() => new()
        {
            Header("naturalHeader", "Natural Stubble", "Natural uses a fixed reference texture metric: resolution improves sampling without changing the groom. Legacy retains the previous renderer. Use a painted or anatomical region mask to restrict the beard."),
            Enum("renderModel", "Strand Model", new[] { "Legacy", "Natural" }, 1, "Existing authored values are retained. Select Legacy to reproduce the previous strand model."),
            Integer("referenceResolution", "Reference Resolution", 256, 4096, 2048, "Natural dimensions are pixels at this reference size on the longest texture axis. Independent of output resolution."),
            Float("rootSpacing", "Root Spacing (reference px)", 3f, 40f, 5.5f, "Potential follicle spacing. Density thins this stable population without moving surviving roots."),
            Float("patchiness", "Regional Density Variation", 0f, 1f, .3f, "Smooth sparse patches, independent of individual strand randomness."),
            Float("fineFraction", "Fine Hair Fraction", 0f, 1f, .18f, "Shorter, finer, lighter secondary hairs among the main stubble."),
            Float("clippedFraction", "Clipped Tip Fraction", 0f, 1f, .8f, "Shaved hairs have clipped ends; the remainder taper naturally. Clipped tips still receive subpixel antialiasing."),
            Float("anatomicalFlow", "Facial Growth Field", 0f, 1f, 1f, "In World Down mode, blends cheek, moustache, chin and neck growth using UMA eye/head landmarks. Falls back to gravity when landmarks are missing. Does not restrict coverage."),
            Float("flowVariation", "Groom Flow Variation (degrees)", 0f, 60f, 18f, "Smooth regional direction changes, separate from per-hair direction variation."),
            Float("flowScale", "Groom Region Size (reference px)", 8f, 256f, 64f, "Size of correlated direction and density regions."),
            Float("grayFraction", "Gray Hair Fraction", 0f, 1f, 0f, "Independent salt-and-pepper population; changing this does not move hairs."),
            ColorParameter("grayColor", "Gray Hair Color", new Color(.42f,.39f,.34f,1f), "Gray hair base color, with the same restrained per-strand variation."),
            Float("opacityVariation", "Opacity Variation", 0f, .8f, .15f, "Independent fractional strand opacity variation."),
            Float("roughnessVariation", "Roughness Variation", 0f, .5f, .06f, "Independent per-strand roughness variation."),
            Header("placementHeader", "Placement & Coverage", "Covers the entire unmasked area by default. Choose a shape only to limit the region further; center, size, rotation and feather apply only to shapes."),
            Enum("placementShape", "Coverage", new[] { "Rectangle", "Ellipse", "Entire Unmasked Area" }, 2, "Generate throughout the unmasked area, or restrict generation to an additional rectangle or ellipse."),
            Float("placementX", "Center X", 0f, 1f, 0.5f, "Horizontal center in normalized texture coordinates."),
            Float("placementY", "Center Y", 0f, 1f, 0.5f, "Vertical center in normalized texture coordinates."),
            Float("placementWidth", "Placement Width", 0.001f, 1f, 0.55f, "Width as a fraction of the texture."),
            Float("placementHeight", "Placement Height", 0.001f, 1f, 0.35f, "Height as a fraction of the texture."),
            Float("placementRotation", "Placement Rotation", -180f, 180f, 0f, "Rotates the placement shape in degrees."),
            Float("edgeFeather", "Edge Feather (px)", 0f, 256f, 24f, "Softens overlay alpha at placement boundaries."),
            Integer("seed", "Seed", 0, 100000, 941, "Deterministically changes strand and skin-detail positions."),
            Float("overallAmount", "Overall Amount", 0f, 1f, 1f, "Final alpha multiplier for all generated channels."),
            Texture(ControlMask, "Control Mask", "Optional grayscale coverage: white allows stubble, black excludes it. Also applies when Coverage is Entire Unmasked Area."),

            Header("hairHeader", "Stubble Strands", "World Down follows gravity along the surface, independent of UV orientation. UV Direction allows manual texture-space alignment."),
            Enum("directionSpace", "Growth Direction", new[] { "World Down", "UV Direction" }, 0, "World Down uses the mesh position and normal maps. On horizontal surfaces it falls back to world forward. UV Direction retains the original texture-space behavior."),
            Enum("profile", "Stubble Profile", new[] { "Facial Hair", "Shaved Head", "Custom / Neutral" }, 0, "Facial Hair keeps the authored measurements; Shaved Head produces shorter, denser, straighter follicles from the same controls."),
            ColorParameter("hairColor", "Hair Color", new Color(0.055f, 0.035f, 0.025f, 1f), "Base stubble color."),
            Float("hairColorVariation", "Color Variation", 0f, 0.35f, .12f, "Natural: hue-preserving exposure variation. Legacy: additive linear color variation."),
            Float("hairLength", "Length (px)", 0.5f, 128f, 3.8f, "Average visible strand length in reference pixels (destination pixels in Legacy)."),
            Float("hairWidth", "Width (px)", 0.2f, 16f, .75f, "Average strand width in reference pixels (destination pixels in Legacy)."),
            Float("density", "Density", 0f, 1f, 0.72f, "Strand population and spacing."),
            Float("hairOpacity", "Hair Opacity", 0f, 1f, 0.88f, "Maximum strand alpha."),
            Float("taper", "Tip Taper", 0.2f, 5f, 1.5f, "Controls how quickly strands narrow toward their tips."),
            Float("directionDegrees", "Direction from Down", -180f, 180f, 0f, "Zero follows the selected down direction. World Down rotates around the surface normal; UV Direction rotates in texture space."),
            Float("directionVariation", "Direction Variation", 0f, 60f, 24f, "Maximum random angular deviation per strand."),
            Float("curvature", "Curvature", 0f, 0.5f, .12f, "Maximum sideways bend as a fraction of strand length."),
            Float("randomPositionX", "Random Position X (px)", 0f, 64f, 2f, "Legacy only: maximum horizontal root offset. Natural uses fully jittered, minimum-distance roots."),
            Float("randomPositionY", "Random Position Y (px)", 0f, 64f, 2f, "Legacy only: maximum vertical root offset. Natural uses fully jittered, minimum-distance roots."),
            Float("lengthVariation", "Length Variation", 0f, 0.95f, .6f, "Random fractional length variation."),
            Float("widthVariation", "Width Variation", 0f, 0.95f, .3f, "Random fractional width variation."),
            Float("hairRoughness", "Hair Roughness", 0f, 1f, 0.46f, "Roughness written under strands; lower values read as shinier."),
            Float("hairHeight", "Hair Height", 0f, 0.49f, .025f, "Raised, rounded hair relief in Normal Control. Zero disables hair relief."),

            Header("shadingHeader", "Shaving Redness & Shadows", "Adds transparent follicle irritation and soft contact shadow beneath the stubble."),
            Float("shadowAmount", "Stubble Shadow", 0f, 1f, .06f, "Opacity of the soft shadow under and around each strand."),
            ColorParameter("shadowColor", "Shadow Color", new Color(0.055f, 0.075f, 0.095f, 1f), "Cool beard-shadow or shaved-scalp shadow tint."),
            Float("shadowSpread", "Shadow Spread (px)", 0f, 16f, .7f, "Soft shadow width beyond each strand."),
            Float("shadowOffset", "Shadow Offset Down (px)", -8f, 8f, .25f, "Moves the contact shadow in the strand-growth direction."),
            Float("rednessAmount", "Shaving Redness", 0f, 1f, .015f, "Localized irritation around hair roots."),
            Float("rednessRadius", "Redness Radius (px)", 0.25f, 32f, 1.1f, "Radius of follicle redness."),
            ColorParameter("rednessColor", "Redness Color", new Color(0.68f, 0.105f, 0.085f, 1f), "Freshly shaved skin tint."),

            Float("follicleDepth", "Follicle Depth", 0f, .1f, .003f, "Small recessed pore at each hair root. Independent of redness; a plugged follicle is replaced by a raised pimple."),
            Float("follicleRadius", "Follicle Radius (px)", .25f, 16f, .75f, "Radius of the shallow follicle depression."),

            Header("skinHeader", "Skin Irritation & Blemishes", "Optional transparent skin shading around and beneath the stubble."),
            Float("rashAmount", "Rash Amount", 0f, 1f, 0f, "Coverage of softly clustered irritation."),
            Float("rashScale", "Rash Cluster Size (px)", 2f, 512f, 72f, "Average size of rash clusters."),
            Float("rashOpacity", "Rash Opacity", 0f, 1f, 0.34f, "Maximum rash alpha."),
            ColorParameter("rashColor", "Rash Color", new Color(0.72f, 0.12f, 0.105f, 1f), "Irritated skin tint."),
            Float("rashRoughness", "Rash Roughness", 0f, 1f, 0.68f, "Roughness of irritated skin."),
            Float("pimpleAmount", "Pimple Amount", 0f, 1f, 0f, "Fraction of eligible hair follicles that become raised pimples."),
            Float("pimpleSpacing", "Pimple Spacing (px)", 2f, 512f, 46f, "Approximate spacing used to select existing hair follicles for pimples; smaller values allow more follicles."),
            Float("pimpleSize", "Pimple Size (px)", 0.5f, 64f, 4f, "Average pimple radius."),
            Float("pimpleHeight", "Pimple Height", 0f, 0.49f, 0.11f, "Peak height of the conical pimple, falling to skin level at its edge."),
            ColorParameter("pimpleColor", "Pimple Color", new Color(0.68f, 0.11f, 0.09f, 1f), "Inflamed pimple tint."),
            ColorParameter("pimpleCenterColor", "Pimple Center Color", new Color(.95f, .82f, .65f, 1f), "Lighter tip color at the center of the raised pimple."),
            Float("spotAmount", "Spot Amount", 0f, 1f, 0f, "Probability of pigment spots."),
            Float("spotSpacing", "Spot Spacing (px)", 2f, 512f, 28f, "Average distance between possible spots."),
            Float("spotSize", "Spot Size (px)", 0.5f, 64f, 2.5f, "Average pigment spot radius."),
            Float("spotHeight", "Spot Height", 0f, 0.49f, 0.015f, "Subtle raised Normal Control response."),
            ColorParameter("spotColor", "Spot Color", new Color(0.24f, 0.075f, 0.035f, 1f), "Pigment spot tint."),
            Float("skinRoughness", "Base Blemish Roughness", 0f, 1f, 0.58f, "Roughness used by pimples and pigment spots."),
            Float("skinMaskStrength", "Skin Color Mask Strength", 0f, 1f, 0.65f, "Alpha multiplier for irritation and blemishes in Skin Color Mask.")
        };

        private readonly struct Settings
        {
            public readonly int renderModel, referenceResolution;
            public readonly float rootSpacing, patchiness, fineFraction, clippedFraction, anatomicalFlow,
                flowVariation, flowScale, grayFraction, opacityVariation, roughnessVariation;
            public readonly Color grayColor;
            public readonly int placementShape, profile, seed, directionSpace;
            public readonly float placementX, placementY, placementWidth, placementHeight,
                placementRotation, edgeFeather, overallAmount, hairColorVariation, hairLength,
                hairWidth, density, hairOpacity, taper, directionDegrees, directionVariation,
                curvature, randomPositionX, randomPositionY, lengthVariation, widthVariation,
                hairRoughness, hairHeight, rashAmount, rashScale, rashOpacity, rashRoughness,
                pimpleAmount, pimpleSpacing, pimpleSize, pimpleHeight, spotAmount, spotSpacing,
                spotSize, spotHeight, skinRoughness, skinMaskStrength, shadowAmount,
                shadowSpread, shadowOffset, rednessAmount, rednessRadius, follicleDepth, follicleRadius;
            public readonly Color hairColor, shadowColor, rednessColor, rashColor, pimpleColor,
                spotColor, pimpleCenterColor;

            public Settings(TexturePaintPluginParameterSet values)
            {
                values ??= new TexturePaintPluginParameterSet();
                renderModel = values.Integer("renderModel", 1);
                referenceResolution = Mathf.Clamp(values.Integer("referenceResolution", 2048), 256, 4096);
                rootSpacing = Mathf.Clamp(values.Float("rootSpacing", 5.5f), 3f, 40f);
                patchiness = Clamp01(values.Float("patchiness", .3f));
                fineFraction = Clamp01(values.Float("fineFraction", .18f));
                clippedFraction = Clamp01(values.Float("clippedFraction", .8f));
                anatomicalFlow = Clamp01(values.Float("anatomicalFlow", 1f));
                flowVariation = Mathf.Clamp(values.Float("flowVariation", 18f), 0f, 60f);
                flowScale = Mathf.Clamp(values.Float("flowScale", 64f), 8f, 256f);
                grayFraction = Clamp01(values.Float("grayFraction", 0f));
                grayColor = values.LinearColor("grayColor", new Color(.42f,.39f,.34f,1f));
                opacityVariation = Mathf.Clamp(values.Float("opacityVariation", .15f), 0f, .8f);
                roughnessVariation = Mathf.Clamp(values.Float("roughnessVariation", .06f), 0f, .5f);
                placementShape = values.Integer("placementShape", 2);
                profile = values.Integer("profile", 0);
                directionSpace = values.Integer("directionSpace", 0);
                placementX = Clamp01(values.Float("placementX", 0.5f));
                placementY = Clamp01(values.Float("placementY", 0.5f));
                placementWidth = Mathf.Clamp(values.Float("placementWidth", 0.55f), 0.001f, 1f);
                placementHeight = Mathf.Clamp(values.Float("placementHeight", 0.35f), 0.001f, 1f);
                placementRotation = values.Float("placementRotation", 0f);
                edgeFeather = Pos(values.Float("edgeFeather", 24f));
                seed = values.Integer("seed", 941);
                overallAmount = Clamp01(values.Float("overallAmount", 1f));
                hairColor = values.LinearColor("hairColor", new Color(0.055f, 0.035f, 0.025f, 1f));
                hairColorVariation = Clamp01(values.Float("hairColorVariation", .12f));
                hairLength = Mathf.Clamp(values.Float("hairLength", 3.8f), 0.5f, 128f);
                hairWidth = Mathf.Clamp(values.Float("hairWidth", .75f), 0.2f, 16f);
                density = Clamp01(values.Float("density", 0.72f));
                hairOpacity = Clamp01(values.Float("hairOpacity", 0.88f));
                taper = Mathf.Clamp(values.Float("taper", 1.5f), 0.2f, 5f);
                directionDegrees = values.Float("directionDegrees", 0f);
                directionVariation = Mathf.Clamp(values.Float("directionVariation", 24f), 0f, 60f);
                curvature = Mathf.Clamp(values.Float("curvature", .12f), 0f, 0.5f);
                randomPositionX = Pos(values.Float("randomPositionX", 2f));
                randomPositionY = Pos(values.Float("randomPositionY", 2f));
                lengthVariation = Mathf.Clamp(values.Float("lengthVariation", .6f), 0f, 0.95f);
                widthVariation = Mathf.Clamp(values.Float("widthVariation", .3f), 0f, 0.95f);
                hairRoughness = Clamp01(values.Float("hairRoughness", 0.46f));
                hairHeight = Mathf.Clamp(values.Float("hairHeight", .025f), 0f, 0.49f);
                shadowAmount = Clamp01(values.Float("shadowAmount", .06f));
                shadowColor = values.LinearColor("shadowColor", new Color(0.055f, 0.075f, 0.095f, 1f));
                shadowSpread = Pos(values.Float("shadowSpread", .7f));
                shadowOffset = values.Float("shadowOffset", .25f);
                rednessAmount = Clamp01(values.Float("rednessAmount", .015f));
                rednessRadius = Mathf.Max(0.25f, values.Float("rednessRadius", 1.1f));
                rednessColor = values.LinearColor("rednessColor", new Color(0.68f, 0.105f, 0.085f, 1f));
                rashAmount = Clamp01(values.Float("rashAmount", 0f));
                rashScale = Mathf.Max(2f, values.Float("rashScale", 72f));
                rashOpacity = Clamp01(values.Float("rashOpacity", 0.34f));
                rashColor = values.LinearColor("rashColor", new Color(0.72f, 0.12f, 0.105f, 1f));
                rashRoughness = Clamp01(values.Float("rashRoughness", 0.68f));
                pimpleAmount = Clamp01(values.Float("pimpleAmount", 0f));
                pimpleSpacing = Mathf.Max(2f, values.Float("pimpleSpacing", 46f));
                pimpleSize = Mathf.Max(0.5f, values.Float("pimpleSize", 4f));
                pimpleHeight = Mathf.Clamp(values.Float("pimpleHeight", 0.11f), 0f, 0.49f);
                follicleDepth = Mathf.Clamp(values.Float("follicleDepth", .003f), 0f, .1f);
                follicleRadius = Mathf.Clamp(values.Float("follicleRadius", .75f), .25f, 16f);
                pimpleCenterColor = values.LinearColor("pimpleCenterColor", new Color(.95f, .82f, .65f, 1f));
                pimpleColor = values.LinearColor("pimpleColor", new Color(0.68f, 0.11f, 0.09f, 1f));
                spotAmount = Clamp01(values.Float("spotAmount", 0f));
                spotSpacing = Mathf.Max(2f, values.Float("spotSpacing", 28f));
                spotSize = Mathf.Max(0.5f, values.Float("spotSize", 2.5f));
                spotHeight = Mathf.Clamp(values.Float("spotHeight", 0.015f), 0f, 0.49f);
                spotColor = values.LinearColor("spotColor", new Color(0.24f, 0.075f, 0.035f, 1f));
                skinRoughness = Clamp01(values.Float("skinRoughness", 0.58f));
                skinMaskStrength = Clamp01(values.Float("skinMaskStrength", 0.65f));
            }
        }

        private readonly struct OutputTarget
        {
            public readonly TexturePaintChannel channel;
            public readonly int width, height;
            private OutputTarget(TexturePaintChannel channel, TexturePaintReadOnlyChannelInfo info)
            { this.channel = channel; width = info.width; height = info.height; }

            public static List<OutputTarget> Find(TexturePaintReadContextV2 source, string surfaceId)
            {
                var result = new List<OutputTarget>();
                foreach (TexturePaintChannel channel in System.Enum.GetValues(
                             typeof(TexturePaintChannel)))
                {
                    if ((OutputChannels & TexturePaintExportTemplate.ToMask(channel)) == 0) continue;
                    TexturePaintReadOnlyChannelInfo info = source.GetChannelInfo(surfaceId, channel);
                    if (info != null) result.Add(new OutputTarget(channel, info));
                }
                return result;
            }
        }

        private sealed class OutputBuffers
        {
            private readonly Color32[] albedo, roughness, skinColorMask, detailMask;
            public readonly Color[] normalControl;
            public readonly bool encodedAlbedo;
            public bool any;
            public OutputBuffers(int count, TexturePaintChannelMask channels, bool encodedAlbedo)
            {
                this.encodedAlbedo = encodedAlbedo;
                albedo = Has(channels, TexturePaintChannel.Albedo) ? new Color32[count] : null;
                roughness = Has(channels, TexturePaintChannel.Roughness) ? new Color32[count] : null;
                normalControl = Has(channels, TexturePaintChannel.NormalControl) ? new Color[count] : null;
                skinColorMask = Has(channels, TexturePaintChannel.SkinColorMask) ? new Color32[count] : null;
                detailMask = Has(channels, TexturePaintChannel.DetailMask) ? new Color32[count] : null;
            }
            public void Set(int index, GeneratedPixel pixel)
            {
                // Compact linear RGB cannot represent subtle near-black pigment changes.
                // Encode color before quantization and declare SRGB on upload; data stays linear.
                if (albedo != null) albedo[index] = encodedAlbedo ? pixel.albedo.gamma : pixel.albedo;
                if (roughness != null) roughness[index] = pixel.roughness;
                if (normalControl != null) normalControl[index] = pixel.normalControl;
                if (skinColorMask != null) skinColorMask[index] = pixel.skinColorMask;
                if (detailMask != null) detailMask[index] = pixel.detailMask;
                any = true;
            }
            public Color32[] For(TexturePaintChannel channel) => channel switch
            {
                TexturePaintChannel.Albedo => albedo,
                TexturePaintChannel.Roughness => roughness,
                TexturePaintChannel.SkinColorMask => skinColorMask,
                TexturePaintChannel.DetailMask => detailMask,
                _ => null
            };
            private static bool Has(TexturePaintChannelMask channels, TexturePaintChannel channel) =>
                (channels & TexturePaintExportTemplate.ToMask(channel)) != 0;
        }

        private struct GeneratedPixel
        {
            public Color albedo, roughness, normalControl, skinColorMask, detailMask;
            public bool Any => albedo.a > 0.0001f || roughness.a > 0.0001f ||
                               normalControl.a > 0.0001f || skinColorMask.a > 0.0001f ||
                               detailMask.a > 0.0001f;
        }
        private struct HairSample
        {
            public float coverage, height, shadow, redness, follicle, pimple, pimpleCore, roughness;
            public Color color;
        }
        private struct SkinSample
        {
            public float rash, spot, spotCore;
        }

        private static TexturePaintPluginParameterDefinition Header(string id, string name,
            string description) => new() { id = id, displayName = name, description = description,
                type = TexturePaintPluginParameterType.Header };
        private static TexturePaintPluginParameterDefinition Float(string id, string name,
            float min, float max, float value, string description) => new()
            { id = id, displayName = name, description = description,
                type = TexturePaintPluginParameterType.Float, minimum = min, maximum = max,
                defaultNumber = value };
        private static TexturePaintPluginParameterDefinition Integer(string id, string name,
            int min, int max, int value, string description) => new()
            { id = id, displayName = name, description = description,
                type = TexturePaintPluginParameterType.Integer, minimum = min, maximum = max,
                defaultNumber = value };
        private static TexturePaintPluginParameterDefinition ColorParameter(string id, string name,
            Color value, string description) => new()
            { id = id, displayName = name, description = description,
                type = TexturePaintPluginParameterType.Color, defaultColor = value };
        private static TexturePaintPluginParameterDefinition Texture(string id, string name,
            string description) => new() { id = id, displayName = name, description = description,
                type = TexturePaintPluginParameterType.Texture };
        private static TexturePaintPluginParameterDefinition Enum(string id, string name,
            string[] options, int value, string description) => new()
            { id = id, displayName = name, description = description,
                type = TexturePaintPluginParameterType.Enum, minimum = 0,
                maximum = options.Length - 1, defaultNumber = value, enumOptions = options };

        private static float ValueNoise(Vector2 p, int seed)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
            float tx = Fade(p.x - x), ty = Fade(p.y - y);
            float a = Mathf.Lerp(Hash(x, y, seed), Hash(x + 1, y, seed), tx);
            float b = Mathf.Lerp(Hash(x, y + 1, seed), Hash(x + 1, y + 1, seed), tx);
            return Mathf.Lerp(a, b, ty);
        }
        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 69069);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0x00ffffffu) / 16777215f;
            }
        }
        private static float SignedHash(int x, int y, int seed) => Hash(x, y, seed) * 2f - 1f;
        private static float Fade(float value) => value * value * (3f - 2f * value);
        private static Vector2 Rotate(Vector2 value, float radians)
        {
            float sin = Mathf.Sin(radians), cos = Mathf.Cos(radians);
            return new Vector2(value.x * cos - value.y * sin,
                value.x * sin + value.y * cos);
        }
        private static float SmoothStep(float min, float max, float value)
        {
            if (Mathf.Abs(max - min) < 0.00001f) return value >= max ? 1f : 0f;
            float t = Mathf.Clamp01((value - min) / (max - min));
            return t * t * (3f - 2f * t);
        }
        private static float Luminance(Color color) =>
            color.r * 0.2126f + color.g * 0.7152f + color.b * 0.0722f;
        private static float Clamp01(float value) => Mathf.Clamp01(value);
        private static float Pos(float value) => Mathf.Max(0f, value);
        private static Color Scalar(float value, float alpha) =>
            new(value, value, value, Mathf.Clamp01(alpha));
        private static Color WithAlpha(Color value, float alpha) =>
            new(value.r, value.g, value.b, Mathf.Clamp01(alpha));
        private static Color AddRgb(Color value, float amount) =>
            new(Mathf.Clamp01(value.r + amount), Mathf.Clamp01(value.g + amount),
                Mathf.Clamp01(value.b + amount), value.a);
        private static Color AlphaOver(Color bottom, Color top)
        {
            float alpha = top.a + bottom.a * (1f - top.a);
            if (alpha <= 0.0001f) return Color.clear;
            return new Color((top.r * top.a + bottom.r * bottom.a * (1f - top.a)) / alpha,
                (top.g * top.a + bottom.g * bottom.a * (1f - top.a)) / alpha,
                (top.b * top.a + bottom.b * bottom.a * (1f - top.a)) / alpha, alpha);
        }
        private static void Accumulate(ref Color sum, ref float weights, Color color, float weight)
        {
            if (weight <= 0f) return;
            sum += color * weight;
            weights += weight;
        }
    }
}
