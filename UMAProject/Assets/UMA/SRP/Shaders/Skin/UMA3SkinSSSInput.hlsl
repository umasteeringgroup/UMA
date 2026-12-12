#ifndef UMA_REALISTIC_SKIN_SSS_INPUT
#define UMA_REALISTIC_SKIN_SSS_INPUT
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/BRDF.hlsl"
// Identical layout in every pass: compatible with the SRP Batcher.
CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
half4 _Base_Color, _SubsurfaceColor;
float4 _Smoothness_Remap, _Ambient_Occlusion_Remap, _Detail_Tiling;
half _BumpScale, _Skinmask_Amount, _DetailNormalMapScale, _Detail_Normal_Scale;
half _Detail_Gloss_Scale, _SSSBlend, _ScatterRadiusMM, _DiffusionWrap;
half _DiffuseNormalStrength, _TransmissionStrength, _TransmissionPower, _SkinIOR;
half _OilLobeWeight, _OilSmoothness, _SpecularAA, _SkinDebug;
half _Metallic, _ShadowScatter, _CurvatureScale, _NormalBlur;
half _ThicknessMinMM, _OcclusionColorBleed, _Contrast;
#ifdef UMA_SKIN_WRINKLES
// Only in "UMA/URP/Realistic Skin SSS Wrinkles"; see UMA3SkinWrinkles.hlsl.
half4 _WrinkleFlushColor;
half _WrinkleNormalStrength, _WrinkleCavityStrength, _WrinkleFlushStrength, _WrinkleStretchFlatten, _WrinkleDebug;
half _WrinkleZone01, _WrinkleZone02, _WrinkleZone03, _WrinkleZone04, _WrinkleZone05;
half _WrinkleZone06, _WrinkleZone07, _WrinkleZone08, _WrinkleZone09, _WrinkleZone10;
half _WrinkleZone11, _WrinkleZone12, _WrinkleZone13, _WrinkleZone14, _WrinkleZone15;
half _WrinkleZone16, _WrinkleZone17, _WrinkleZone18, _WrinkleZone19, _WrinkleZone20;
half _WrinkleZone21, _WrinkleZone22, _WrinkleZone23, _WrinkleZone24, _WrinkleZone25;
half _WrinkleZone26, _WrinkleZone27;
#endif
CBUFFER_END
TEXTURE2D(_MaskMap); SAMPLER(sampler_MaskMap);
TEXTURE2D(_Skinmask); SAMPLER(sampler_Skinmask);
TEXTURE2D(_DetailNormalMap); SAMPLER(sampler_DetailNormalMap);
TEXTURE2D(_SkinControlMap); SAMPLER(sampler_SkinControlMap);
TEXTURE2D(_SkinScatterLUT);
SAMPLER(sampler_trilinear_repeat);

#ifdef UMA_SKIN_DEBUG_MAPS
// Compiled only into "UMA/URP/Realistic Skin SSS Debug". The production shader never defines
// UMA_SKIN_DEBUG_MAPS, so none of this exists in it. Values match UMA.Editors.UMASkinDebugMap.
// _SkinDebugMap is deliberately outside UnityPerMaterial: the two shaders keep one buffer layout.
float _SkinDebugMap;
#define SKIN_DEBUG_LIT 0
#define SKIN_DEBUG_ALBEDO_MAP 1
#define SKIN_DEBUG_NORMAL_MAP 2
#define SKIN_DEBUG_MASK_SCATTERING 3
#define SKIN_DEBUG_MASK_OCCLUSION 4
#define SKIN_DEBUG_MASK_DETAIL_COVERAGE 5
#define SKIN_DEBUG_MASK_SMOOTHNESS 6
#define SKIN_DEBUG_TINT_PROTECTION 7
#define SKIN_DEBUG_DETAIL_ALBEDO 8
#define SKIN_DEBUG_DETAIL_NORMAL 9
#define SKIN_DEBUG_DETAIL_SMOOTHNESS 10
#define SKIN_DEBUG_CONTROL_MAP 11
#define SKIN_DEBUG_CONTROL_PORES 12
#define SKIN_DEBUG_FINAL_ALBEDO 13
#define SKIN_DEBUG_FINAL_SMOOTHNESS 14
#define SKIN_DEBUG_SHADING_NORMAL 15
#define SKIN_DEBUG_VERTEX_NORMAL 16
#define SKIN_DEBUG_VERTEX_TANGENT 17
#define SKIN_DEBUG_UV_CHECKER 18
#define SKIN_DEBUG_DETAIL_UV_CHECKER 19
#define SKIN_DEBUG_VERTEX_COLOR 20
#define SKIN_DEBUG_LIT_WITHOUT_NORMAL_MAP 21
#define SKIN_DEBUG_LIT_WITHOUT_DETAIL 22
#define SKIN_DEBUG_LIT_WITHOUT_OCCLUSION 23
#define SKIN_DEBUG_LIT_WITHOUT_SMOOTHNESS_MAP 24
#define SKIN_DEBUG_DIFFUSE_LIGHT 25
#define SKIN_DEBUG_REFLECTION 26
#define SKIN_DEBUG_TRANSMISSION 27
#define SKIN_DEBUG_CURVATURE 28
#define SKIN_DEBUG_THICKNESS 29
#define SKIN_DEBUG_DIFFUSE_NORMAL 30
bool SkinDebugIs(float view) { return abs(_SkinDebugMap - view) < 0.5; }
#endif

// The material's radius is the distance that holds about three quarters of the scattered light.
// The diffusion profile's own distance parameter is this fraction of it. With the default radius
// and color this gives 0.76 / 0.29 / 0.17 mm for red / green / blue.
#define SKIN_RADIUS_TO_DISTANCE 0.303
// Pores and fine lines are about this wide. Used to fade pore detail out of diffuse lighting.
#define SKIN_DETAIL_FEATURE_METERS 0.0004
// Size and blue-channel marker of the lookup texture, as written by UMASkinScatterLUTGenerator.
#define SKIN_LOOKUP_SIZE float2(256.0, 64.0)
#define SKIN_LOOKUP_MARKER 0.25
// _TransmissionStrength of 0.25 is the physically scaled amount.
#define SKIN_TRANSMISSION_SCALE 4.0
// Slope variance (mean of x^2 + y^2 of the detail normal) of the detail map at full strength, and the
// mip range over which its pores average away. Measured on UMA's skin detail maps: the variance at mip 0
// is about 0.07 and is gone by mip 4 to 5. SampleSkin turns it into SkinData.detailVariance.
#define SKIN_DETAIL_SLOPE_VARIANCE 0.07
#define SKIN_DETAIL_FILTER_MIP_START 1.0
#define SKIN_DETAIL_FILTER_MIP_END 4.5

struct SkinData
{
    SurfaceData surface;
    half3 macroNormalTS;
    half2 detailNormalXY;
    half scatter;
    half transmission;
    half oil;
    half detailVariance; // pore slope variance the detail map's mipmaps have averaged away
};

#ifdef UMA_SKIN_WRINKLES
#include "UMA3SkinWrinkles.hlsl"
#endif

// Detail map coordinates: the mesh's fourth UV channel when it has one, otherwise the base UV.
// UMASkinDetailUVUtility bakes that channel so pores keep one size on the surface across texture
// tiles laid out at different scales. Baked coordinates are never below 1. A mesh without the channel supplies
// (0,0), and an ordinary 0..1 layout left in the channel is below 1 too: both keep the base UV.
float2 SkinDetailUV(float2 baseUV, float2 meshDetailUV)
{
    return all(meshDetailUV >= 0.999) ? meshDetailUV : baseUV;
}

SkinData SampleSkin(float2 uv, float2 detailUV)
{
    SkinData s = (SkinData)0;
    half4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
    half4 controls = SAMPLE_TEXTURE2D(_SkinControlMap, sampler_SkinControlMap, uv);
    #ifdef UMA_SKIN_DEBUG_MAPS
    if (SkinDebugIs(SKIN_DEBUG_LIT_WITHOUT_OCCLUSION)) mask.g = 1;
    if (SkinDebugIs(SKIN_DEBUG_LIT_WITHOUT_SMOOTHNESS_MAP)) mask.a = 0.5;
    if (SkinDebugIs(SKIN_DEBUG_LIT_WITHOUT_DETAIL)) mask.b = 0;
    #endif
    half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
    // Contrast pivots on mid-grey like Shader Graph's Contrast node: pow(0.5, 2.2) in linear space is sRGB 0.5.
    // Applied to the albedo map before Skin Tint. At 1 the albedo is used exactly as sampled.
    if (_Contrast != 1) albedo = saturate((albedo - 0.2176376) * _Contrast + 0.2176376);
    // UMA's skin mask protects eyes/lips/nails from tint; it is NOT a thickness map.
    half3 protection = saturate(SAMPLE_TEXTURE2D(_Skinmask, sampler_Skinmask, uv).rgb * _Skinmask_Amount);
    albedo *= lerp(_Base_Color.rgb, half3(1,1,1), protection);
    half detailMask = saturate(mask.b * controls.a);
    half4 detail = SAMPLE_TEXTURE2D(_DetailNormalMap, sampler_DetailNormalMap, detailUV * _Detail_Tiling.xy) * 2 - 1;
    // The detail map's smallest mip level is its average. Coverage fades albedo and smoothness detail toward
    // that average, not toward zero: a map whose channel is not centered on 0.5 then keeps the skin's overall
    // brightness and gloss the same where the coverage mask is dark as where it is white.
    half4 detailAverage = SAMPLE_TEXTURE2D_LOD(_DetailNormalMap, sampler_DetailNormalMap, float2(0.5, 0.5), 16) * 2 - 1;
    // Matches the existing HDRP-style UMA packed detail contract (normal in AG).
    half2 detailXY = detail.ag * _Detail_Normal_Scale * detailMask;
    // Pores smaller than a pixel are averaged flat by the detail map's mipmaps. Their slopes do not
    // disappear from real skin: they widen the highlight. The lost part of the map's slope variance is
    // handed to the reflection lobes (Toksvig), so distant skin turns satin instead of plastic-smooth.
    float detailLod = CALCULATE_TEXTURE2D_LOD(_DetailNormalMap, sampler_DetailNormalMap, detailUV * _Detail_Tiling.xy);
    s.detailVariance = SKIN_DETAIL_SLOPE_VARIANCE * Sq(_Detail_Normal_Scale * detailMask)
        * smoothstep(SKIN_DETAIL_FILTER_MIP_START, SKIN_DETAIL_FILTER_MIP_END, detailLod);
    half3 detailNormal = half3(detailXY, sqrt(saturate(1 - dot(detailXY, detailXY))));
    half3 macroNormal = SampleNormal(uv, TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), _BumpScale);
    #ifdef UMA_SKIN_DEBUG_MAPS
    if (SkinDebugIs(SKIN_DEBUG_LIT_WITHOUT_NORMAL_MAP)) macroNormal = half3(0, 0, 1);
    #endif
    s.macroNormalTS = macroNormal;
    s.detailNormalXY = detailXY;
    s.surface.normalTS = normalize(BlendNormalRNM(macroNormal, detailNormal));
    s.surface.albedo = max(0, albedo * (1 + lerp(detailAverage.r, detail.r, detailMask) * _DetailNormalMapScale));
    s.surface.smoothness = saturate(lerp(_Smoothness_Remap.x, _Smoothness_Remap.y, mask.a)
        + lerp(detailAverage.b, detail.b, detailMask) * _Detail_Gloss_Scale);
    s.surface.occlusion = saturate(lerp(_Ambient_Occlusion_Remap.x, _Ambient_Occlusion_Remap.y, mask.g));
    half f0 = Sq((_SkinIOR - 1) / (_SkinIOR + 1));
    s.surface.specular = f0.xxx;
    s.surface.metallic = saturate(_Metallic);
    s.surface.alpha = 1;
    s.scatter = saturate(mask.r * controls.r * _SSSBlend);
    s.transmission = saturate(mask.r * controls.b) * _TransmissionStrength * SKIN_TRANSMISSION_SCALE;
    s.oil = saturate(_OilLobeWeight * controls.g);
    #ifdef UMA_SKIN_WRINKLES
    SkinApplyWrinkles(uv, s);
    #endif
    return s;
}

#ifdef UMA_SKIN_DEBUG_MAPS
// A stored value, shown so that the gray on screen is the value in the texture.
half3 SkinDebugData(half3 value)
{
    #ifdef UNITY_COLORSPACE_GAMMA
    return saturate(value);
    #else
    return SRGBToLinear(saturate(value));
    #endif
}

// One square per unit of the given coordinates; red rises along U and green along V inside each square.
half3 SkinDebugChecker(float2 coordinates)
{
    float2 square = floor(coordinates);
    half odd = frac((square.x + square.y) * 0.5) * 2.0;
    float2 inside = frac(coordinates);
    return SkinDebugData(lerp(0.30, 0.85, odd) * half3(lerp(0.55, 1.0, inside.x), lerp(0.55, 1.0, inside.y), 1.0));
}

// The views that show one input or one mesh attribute by itself. False for the lit views.
bool SkinDebugMapColor(float2 uv, float2 detailUV, half3 vertexNormalWS, half3 vertexTangentWS, half3 vertexColor,
    SkinData s, half3 shadingNormalWS, out half3 color)
{
    color = 0;
    if (_SkinDebugMap < 0.5) return false;
    half4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
    half4 controls = SAMPLE_TEXTURE2D(_SkinControlMap, sampler_SkinControlMap, uv);
    half4 detail = SAMPLE_TEXTURE2D(_DetailNormalMap, sampler_DetailNormalMap, detailUV * _Detail_Tiling.xy);
    if (SkinDebugIs(SKIN_DEBUG_ALBEDO_MAP)) color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
    else if (SkinDebugIs(SKIN_DEBUG_NORMAL_MAP)) color = SkinDebugData(SampleNormal(uv, TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), 1.0) * 0.5 + 0.5);
    else if (SkinDebugIs(SKIN_DEBUG_MASK_SCATTERING)) color = SkinDebugData(mask.rrr);
    else if (SkinDebugIs(SKIN_DEBUG_MASK_OCCLUSION)) color = SkinDebugData(mask.ggg);
    else if (SkinDebugIs(SKIN_DEBUG_MASK_DETAIL_COVERAGE)) color = SkinDebugData(mask.bbb);
    else if (SkinDebugIs(SKIN_DEBUG_MASK_SMOOTHNESS)) color = SkinDebugData(mask.aaa);
    else if (SkinDebugIs(SKIN_DEBUG_TINT_PROTECTION)) color = SkinDebugData(SAMPLE_TEXTURE2D(_Skinmask, sampler_Skinmask, uv).rgb);
    else if (SkinDebugIs(SKIN_DEBUG_DETAIL_ALBEDO)) color = SkinDebugData(detail.rrr);
    else if (SkinDebugIs(SKIN_DEBUG_DETAIL_NORMAL))
    {
        half2 xy = detail.ag * 2 - 1;
        color = SkinDebugData(half3(xy, sqrt(saturate(1 - dot(xy, xy)))) * 0.5 + 0.5);
    }
    else if (SkinDebugIs(SKIN_DEBUG_DETAIL_SMOOTHNESS)) color = SkinDebugData(detail.bbb);
    else if (SkinDebugIs(SKIN_DEBUG_CONTROL_MAP)) color = SkinDebugData(controls.rgb);
    else if (SkinDebugIs(SKIN_DEBUG_CONTROL_PORES)) color = SkinDebugData(controls.aaa);
    else if (SkinDebugIs(SKIN_DEBUG_FINAL_ALBEDO)) color = s.surface.albedo;
    else if (SkinDebugIs(SKIN_DEBUG_FINAL_SMOOTHNESS)) color = SkinDebugData(s.surface.smoothness.xxx);
    else if (SkinDebugIs(SKIN_DEBUG_SHADING_NORMAL)) color = SkinDebugData(shadingNormalWS * 0.5 + 0.5);
    else if (SkinDebugIs(SKIN_DEBUG_VERTEX_NORMAL)) color = SkinDebugData(vertexNormalWS * 0.5 + 0.5);
    else if (SkinDebugIs(SKIN_DEBUG_VERTEX_TANGENT)) color = SkinDebugData(vertexTangentWS * 0.5 + 0.5);
    else if (SkinDebugIs(SKIN_DEBUG_UV_CHECKER)) color = SkinDebugChecker(uv * 32.0);
    else if (SkinDebugIs(SKIN_DEBUG_DETAIL_UV_CHECKER)) color = SkinDebugChecker(detailUV * _Detail_Tiling.xy);
    else if (SkinDebugIs(SKIN_DEBUG_VERTEX_COLOR)) color = vertexColor;
    else return false;
    return true;
}
#endif

// The macro normal map as diffuse lighting sees it in one color channel: read with a footprint as
// wide as that channel's scattering, so wrinkles soften in red and stay crisper in blue.
// uvDx/uvDy are the screen-space UV derivatives already widened to the footprint.
half3 SampleSkinDiffuseNormal(float2 uv, float2 uvDx, float2 uvDy, half2 detailXY)
{
    half3 n = UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_BumpMap, sampler_trilinear_repeat, uv, uvDx, uvDy), _BumpScale);
    #ifdef UMA_SKIN_DEBUG_MAPS
    if (SkinDebugIs(SKIN_DEBUG_LIT_WITHOUT_NORMAL_MAP)) n = half3(0, 0, 1);
    #endif
    #ifdef UMA_SKIN_WRINKLES
    n = SkinWrinkleDiffuseNormal(n, uv, uvDx, uvDy);
    #endif
    half3 detailNormal = half3(detailXY, sqrt(saturate(1 - dot(detailXY, detailXY))));
    return normalize(BlendNormalRNM(n, detailNormal));
}

// URP's specular workflow ignores SurfaceData.metallic. Blend explicitly so the
// skin IOR remains unchanged at zero and both reflection lobes become metallic.
void InitializeSkinBRDFData(SurfaceData surface, out BRDFData brdf)
{
    half metallic = saturate(_Metallic);
    half oneMinusReflectivity = (1 - ReflectivitySpecular(surface.specular)) * (1 - metallic);
    half3 specular = lerp(surface.specular, surface.albedo, metallic);
    InitializeBRDFDataDirect(surface.albedo, surface.albedo * oneMinusReflectivity,
        specular, 1 - oneMinusReflectivity, oneMinusReflectivity,
        surface.smoothness, surface.alpha, brdf);
}

// Used by URP's lightmapping pass. No light-dependent color or emission is baked.
void InitializeStandardLitSurfaceData(float2 uv, out SurfaceData surfaceData)
{
    surfaceData = SampleSkin(uv, uv).surface;
}
#endif
