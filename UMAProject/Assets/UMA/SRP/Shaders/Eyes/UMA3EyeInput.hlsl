#ifndef UMA_EYE_IRIS_INPUT
#define UMA_EYE_IRIS_INPUT
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
// Identical layout in every pass: compatible with the SRP Batcher.
CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
// Set by UMA for a UMA Material in Use Existing Textures mode whose shader has _OverlayCount:
// overlay N's tint and additive colour for texture channel 0, and overlay 1's rectangle on the slot.
half4 _Tint0_0, _Add0_0, _Tint1_0, _Add1_0;
float4 _UV_Offset1;
half4 _SpecColor;
half4 _IrisInnerColor, _IrisRingColor, _IrisLimbalColor;
float4 _IrisRadii;
half _OverlayCount, _BumpScale, _Smoothness, _IrisPattern;
half _IrisBlendPosition, _IrisBlendSoftness, _IrisRingPosition, _IrisRingWidth;
half _IrisRingIrregularity, _IrisLimbalWidth, _IrisLimbalSoftness, _IrisStreaks;
half _IrisFibreInfluence, _IrisSeed, _EyeDebug;
half _EyeSocketShade, _EyeSocketShadeStart, _EyeSocketShadeEnd, _EyeLidShade, _EyeLowerLidShade;
CBUFFER_END
TEXTURE2D(_BaseMap1); SAMPLER(sampler_BaseMap1);

// Where the colours of a colour set go on the iris. All positions are 0 at the pupil edge and 1 at the
// outer edge of the iris.
struct IrisPattern
{
    half blendPosition;   // where the inner colour gives way to the iris colour
    half blendSoftness;   // width of that change
    half ringPosition;    // centre of the collarette ring
    half ringWidth;
    half ringIrregularity;
    half limbalWidth;     // width of the ring at the outer edge
    half limbalSoftness;  // 0 hard inner edge, 1 fades over the whole width
    half streaks;         // how far the colour borders follow the radial fibres
    half innerAmount;     // 0 leaves the inner colour out of this pattern
    half ringAmount;      // 0 leaves the ring colour out of this pattern
};

IrisPattern MakeIrisPattern(half bp, half bs, half rp, half rw, half ri, half lw, half ls, half st, half ia, half ra)
{
    IrisPattern p;
    p.blendPosition = bp; p.blendSoftness = bs; p.ringPosition = rp; p.ringWidth = rw; p.ringIrregularity = ri;
    p.limbalWidth = lw; p.limbalSoftness = ls; p.streaks = st; p.innerAmount = ia; p.ringAmount = ra;
    return p;
}

// _IrisPattern: 0 uses the material's own pattern sliders, 1 and up are the built-in patterns.
// The pattern only places colours; which colours those are comes from the colour set, so every pattern
// works with every colour set.
IrisPattern GetIrisPattern()
{
    int index = (int)round(_IrisPattern);
    // 1 Plain: iris colour with the outer ring only.
    if (index == 1) return MakeIrisPattern(0.40, 0.30, 0.25, 0.08, 0.5, 0.16, 1.00, 0.5, 0, 0);
    // 2 Hazel: inner colour around the pupil fading out in a broad, ragged band.
    if (index == 2) return MakeIrisPattern(0.42, 0.40, 0.25, 0.08, 0.5, 0.14, 1.00, 0.9, 1, 0);
    // 3 Central: a small, fairly even disc of the inner colour around the pupil (central heterochromia).
    if (index == 3) return MakeIrisPattern(0.28, 0.10, 0.25, 0.08, 0.5, 0.14, 1.00, 0.35, 1, 0);
    // 4 Collarette: a thin, broken ring of the ring colour around the pupil and nothing inside it.
    if (index == 4) return MakeIrisPattern(0.20, 0.10, 0.20, 0.10, 0.85, 0.16, 0.80, 0.6, 0, 1);
    // 5 Starburst: the inner colour runs outward in long spikes along the fibres.
    if (index == 5) return MakeIrisPattern(0.38, 0.55, 0.25, 0.08, 0.5, 0.14, 1.00, 2.2, 1, 0);
    // 6 Halo: inner colour at the pupil, a ring around it and a wide outer ring.
    if (index == 6) return MakeIrisPattern(0.16, 0.12, 0.30, 0.14, 0.55, 0.24, 0.60, 0.5, 1, 1);
    // 7 Rings: inner fill out to a clear ring halfway across the iris.
    if (index == 7) return MakeIrisPattern(0.50, 0.25, 0.55, 0.10, 0.40, 0.18, 0.80, 0.5, 1, 1);
    return MakeIrisPattern(_IrisBlendPosition, _IrisBlendSoftness, _IrisRingPosition, _IrisRingWidth,
        _IrisRingIrregularity, _IrisLimbalWidth, _IrisLimbalSoftness, _IrisStreaks, 1, 1);
}

float IrisHash(float n)
{
    return frac(sin(n * 127.1 + _IrisSeed * 311.7) * 43758.5453);
}

// Smooth noise around the iris. a01 is the angle as 0..1; a whole number of cells keeps it seamless
// where the angle wraps.
float IrisAngleNoise(float a01, float cells)
{
    float x = a01 * cells;
    float i = floor(x);
    float f = frac(x);
    f = f * f * (3 - 2 * f);
    return lerp(IrisHash(fmod(i, cells) + cells), IrisHash(fmod(i + 1, cells) + cells), f);
}

struct EyeSurface
{
    half3 albedo;
    half3 normalTS;
    half irisMask;   // 1 on the iris, 0 on the sclera and in the pupil
    half3 weights;   // inner, ring and outer-ring amounts, for the diagnostic view
    half shade;      // 1 unshaded; below 1 where the socket and the upper lid keep light off the eye
};

// The eyeball sits in a socket, under a lid and lashes, and the mesh has nothing that casts that shadow on it.
// Lit evenly, the eye white comes out brighter than the skin around it and the character stares. This darkens
// the eye away from the iris (toward the corners of the eye), toward the top (under the upper lid) and, less,
// toward the bottom (against the lower lid). Shading the top alone leaves a bright crescent along the lower lid.
// Distances are in iris radii from the centre of the iris, so the shade follows the iris texture's layout;
// V is up on both eyes. The shade is fixed to the eyeball: it turns with the eye.
half EyeShade(float2 uv)
{
    float2 centre = _UV_Offset1.xy + _IrisRadii.zw * _UV_Offset1.zw;
    float2 p = (uv - centre) / max(_IrisRadii.y * _UV_Offset1.zw, 0.0001);
    half socket = smoothstep(_EyeSocketShadeStart, max(_EyeSocketShadeEnd, _EyeSocketShadeStart + 0.01), length(p));
    half lid = smoothstep(-0.2, 0.7, p.y);
    half lowerLid = smoothstep(-0.25, -0.85, p.y);
    return (1 - _EyeSocketShade * socket) * (1 - _EyeLidShade * lid) * (1 - _EyeLowerLidShade * lowerLid);
}

// Colours the iris and lays it over the eye base, the way UMA's atlas lays overlay 1 over overlay 0:
// base * (1 - iris alpha) + (iris * colour + additive) * iris alpha. With no colour set (every set colour's
// alpha at 0) the result is that blend with the Eyes colour alone.
EyeSurface SampleEye(float2 uv)
{
    EyeSurface s = (EyeSurface)0;
    half4 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
    half3 baseColor = baseTex.rgb * _Tint0_0.rgb + _Add0_0.rgb;
    s.normalTS = SampleNormal(uv, TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), _BumpScale);
    s.albedo = saturate(baseColor);
    s.shade = EyeShade(uv);
    if (_OverlayCount < 1.5) return s;

    // The iris overlay's own UV: its rectangle on the slot comes from the recipe.
    float2 irisUV = (uv - _UV_Offset1.xy) / max(_UV_Offset1.zw, 0.0001);
    half4 iris = SAMPLE_TEXTURE2D(_BaseMap1, sampler_BaseMap1, irisUV);
    half inside = all(irisUV >= 0) && all(irisUV <= 1) ? 1 : 0;
    half mask = iris.a * inside;

    float2 p = irisUV - _IrisRadii.zw;
    float r = length(p);
    half t = saturate((r - _IrisRadii.x) / max(_IrisRadii.y - _IrisRadii.x, 0.0001));
    float a01 = atan2(p.y, p.x) * 0.15915494 + 0.5;

    IrisPattern pattern = GetIrisPattern();
    half broad = IrisAngleNoise(a01, 5) * 0.6 + IrisAngleNoise(a01, 13) * 0.4;
    half fine = IrisAngleNoise(a01, 37) * 0.6 + IrisAngleNoise(a01, 89) * 0.4;
    half fibre = dot(iris.rgb, half3(0.299, 0.587, 0.114));
    // Bright fibres carry the pupil-side colours further out, so borders follow the texture's detail.
    half fibreShift = (fibre - 0.18) * _IrisFibreInfluence;
    // Spikes: sharpen the fine noise so a few fibres reach much further than the rest.
    half spikes = fine * fine * (3 - 2 * fine);
    half border = (broad - 0.5) * 0.18 + (spikes - 0.35) * 0.22;
    half tInner = t - border * pattern.streaks - fibreShift;

    half halfSoft = max(pattern.blendSoftness * 0.5, 0.005);
    half wInner = (1 - smoothstep(pattern.blendPosition - halfSoft, pattern.blendPosition + halfSoft, tInner))
        * pattern.innerAmount * _IrisInnerColor.a;

    half ringCentre = pattern.ringPosition + (broad - 0.5) * 0.22 * pattern.ringIrregularity;
    half ringHalf = max(pattern.ringWidth * 0.5 * lerp(1, 0.45 + 1.1 * fine, pattern.ringIrregularity), 0.004);
    half ringDist = abs(t - fibreShift * 0.5 - ringCentre) / ringHalf;
    half wRing = (1 - smoothstep(0.35, 1, ringDist)) * lerp(1, saturate(0.35 + 1.3 * spikes), pattern.ringIrregularity)
        * pattern.ringAmount * _IrisRingColor.a;

    half limbalStart = 1 - pattern.limbalWidth;
    half wLimbal = smoothstep(limbalStart, limbalStart + max(pattern.limbalWidth * pattern.limbalSoftness, 0.01), t)
        * _IrisLimbalColor.a;

    half3 irisColor = _Tint1_0.rgb;
    irisColor = lerp(irisColor, _IrisInnerColor.rgb, wInner);
    irisColor = lerp(irisColor, _IrisRingColor.rgb, wRing);
    irisColor = lerp(irisColor, _IrisLimbalColor.rgb, wLimbal);

    // The iris texture is close to black at its rim; lift it where the outer ring sits so that ring shows its
    // own colour. A dark ring colour still gives a dark ring.
    half3 fibreColor = lerp(iris.rgb, max(iris.rgb, 0.2), wLimbal);
    half3 irisAlbedo = fibreColor * irisColor + _Add1_0.rgb;
    s.albedo = saturate(lerp(baseColor, irisAlbedo, mask));
    s.irisMask = mask;
    s.weights = half3(wInner, wRing, wLimbal) * mask;
    return s;
}

SurfaceData EyeSurfaceData(EyeSurface eye)
{
    SurfaceData surface = (SurfaceData)0;
    surface.albedo = eye.albedo * eye.shade;
    surface.specular = _SpecColor.rgb * eye.shade;
    surface.smoothness = _Smoothness;
    surface.normalTS = eye.normalTS;
    surface.occlusion = 1;
    surface.alpha = 1;
    return surface;
}
#endif
