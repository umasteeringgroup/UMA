#ifndef UMA_SWEPT_HAIR_INCLUDED
#define UMA_SWEPT_HAIR_INCLUDED
#define _ALPHATEST_ON 1
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
TEXTURE2D(_OcclusionMap); SAMPLER(sampler_OcclusionMap);
TEXTURE2D(_DepthMap); SAMPLER(sampler_DepthMap);
TEXTURE2D(_StrandIdMap); SAMPLER(sampler_StrandIdMap);
TEXTURE2D(_FlowMap); SAMPLER(sampler_FlowMap);
CBUFFER_START(UnityPerMaterial)
    half _DitheredOpacity, _Coverage, _AlphaDensity;
    float4 _BaseMap_ST;
    half4 _BaseColor, _RootColor, _TipColor, _SpecularColor, _SecondaryColor, _TransmissionColor;
    half _RootFade, _ColorPower, _TextureColor, _DepthInfluence, _StrandVariation, _ClumpVariation;
    half _SpecularStrength, _Smoothness, _SpecularShift, _SecondaryStrength, _SecondarySmoothness, _SecondaryShift;
    half _Transmission, _DiffuseWrap, _AmbientStrength, _BumpScale, _Cutoff, _ShadowCutoff;
    half _AlphaToCoverage, _VertexColorInfluence, _VertexAlphaInfluence, _DebugView;
    half _OcclusionStrength, _UseDepthMap, _RootOpacityFade, _HybridCore;
    half _RootDarkening, _StrandIdColor, _StrandIdShift, _FlowStrength;
CBUFFER_END

struct HairAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv : TEXCOORD0;
    float2 strand : TEXCOORD1; // normalized root->tip, stable strand random
    float2 clump : TEXCOORD2;  // stable parent-clump random, inspection mask
    half4 color : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};
struct HairVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    half3 normalWS : TEXCOORD1;
    half3 strandWS : TEXCOORD2;
    float2 uv : TEXCOORD3;
    float4 data : TEXCOORD4;
    half4 color : COLOR;
    half fog : TEXCOORD5;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};
HairVaryings HairVertex(HairAttributes input)
{
    HairVaryings output = (HairVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs frame = GetVertexNormalInputs(input.normalOS, input.tangentOS);
    output.positionCS = position.positionCS;
    output.positionWS = position.positionWS;
    output.normalWS = frame.normalWS;
    output.strandWS = frame.tangentWS;
    output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
    output.data = float4(input.strand, input.clump);
    output.color = input.color;
    output.fog = ComputeFogFactor(position.positionCS.z);
    return output;
}

half HairRootTipBlend(HairVaryings input)
{
    return pow(saturate(input.data.x / max(_RootFade, 0.001h)), max(_ColorPower, 0.001h));
}
half HairStrandOpacity(HairVaryings input)
{
    // UV1 stores unflipped root-to-tip length, so rotating/flipping atlas UVs cannot
    // move this fade to the tip. Zero preserves existing materials exactly.
    half rootOpacity = _RootOpacityFade > 0 ? smoothstep(0.0h, _RootOpacityFade, (half)input.data.x) : 1.0h;
    half tintOpacity = lerp(saturate(_RootColor.a), saturate(_TipColor.a), HairRootTipBlend(input));
    return rootOpacity * tintOpacity * saturate(_BaseColor.a) *
        saturate(lerp(1.0h, input.color.a, _VertexAlphaInfluence));
}
half HairAlpha(HairVaryings input, half atlasAlpha)
{
    // Density boosts the atlas only, never the artist's root/tip opacity.
    return HairStrandOpacity(input) * saturate(atlasAlpha * _AlphaDensity);
}
void HairSoftCoverage(half alpha, HairVaryings input)
{
    // Strand-specific, stationary screen-door opacity: different overlapping cards
    // do not share a single coverage mask. The same function is used by all passes.
    if (_DitheredOpacity > 0.5h)
    {
        float2 offset = input.data.y * float2(137.23, 91.73);
        clip(alpha * _Coverage - InterleavedGradientNoise(input.positionCS.xy + offset, 0) - 0.00001h);
    }
}
half HairClip(half alpha, HairVaryings input)
{
    #if defined(SHADER_STAGE_FRAGMENT)
    #if defined(UMA_HAIR_ALPHA_BLEND)
        alpha *= _Coverage;
        clip(alpha - 0.0001h);
        return alpha;
    #else
    // A paired transparent pass owns fading roots/tips. Writing opaque color/depth
    // here would replace a soft fade with a hard cutoff (especially at low cutoff).
    // Keep standalone cutout behavior unchanged; this is enabled only for Hybrid.
    if (_HybridCore > 0.5h) clip(HairStrandOpacity(input) * saturate(_Coverage) - 0.999h);
    if (_DitheredOpacity > 0.5h)
    {
        // One threshold, not hard clipping followed by another raw-alpha rejection.
        half coverage = SharpenAlphaStrict(alpha, max(_Cutoff, 0.0001h));
        HairSoftCoverage(coverage, input); return 1;
    }
    if (_AlphaToCoverage > 0.5h && IsAlphaToMaskAvailable()) return AlphaClip(alpha, max(_Cutoff, 0.0001h));
    clip(alpha - max(_Cutoff, 0.0001h));
    // Surviving cutouts are opaque. Never feed raw texture alpha into an MSAA mask
    // when rendering outside the pipeline's alpha-to-coverage-aware path.
    return 1;
    #endif
    #endif
    return alpha;
}
void HairUVBasis(HairVaryings input, inout half3 side, inout half3 t)
{
    // Build the texture basis from actual atlas UVs. This handles flipped strip regions
    // without reversing the longitudinal tangent used by the anisotropic highlights.
    float3 dx = ddx(input.positionWS), dy = ddy(input.positionWS);
    float2 ux = ddx(input.uv), uy = ddy(input.uv);
    float determinant = ux.x * uy.y - ux.y * uy.x;
    if (abs(determinant) > 1e-12)
    {
        float signUV = determinant < 0 ? -1 : 1;
        side = SafeNormalize((dx * uy.y - dy * ux.y) * signUV);
        t = SafeNormalize((dy * ux.x - dx * uy.x) * signUV);
    }
}
half3 HairNormal(HairVaryings input, half faceSign)
{
    half3 n = normalize(input.normalWS) * faceSign;
    half3 t = SafeNormalize(input.strandWS - n * dot(n, input.strandWS));
    half3 side = SafeNormalize(cross(n, t));
    half3 map = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
    HairUVBasis(input, side, t);
    return normalize(side * map.x + t * map.y + n * map.z);
}
half3 HairFlowTangent(HairVaryings input, half3 n, half3 t, half2 flow)
{
    // Flow RG is a direction in atlas UV space (G = along V). Derivatives are taken before
    // the data-dependent exit so they stay valid across the quad.
    half3 side = SafeNormalize(cross(n, t)), along = t;
    HairUVBasis(input, side, along);
    half3 flowWS = side * flow.x + along * (flow.y * (dot(along, t) < 0 ? -1.0h : 1.0h));
    // Flipped regions run V tip-to-root; keep the card's root-to-tip sign the lobes expect.
    flowWS = SafeNormalize(flowWS - n * dot(n, flowWS));
    // Zero strength preserves existing materials exactly; a direction-less texel keeps the card axis.
    if (_FlowStrength <= 0 || dot(flow, flow) < 0.01h) return t;
    return SafeNormalize(lerp(t, flowWS, saturate(_FlowStrength)));
}
half HairLobe(half3 tangent, half3 normal, half3 halfVector, half shift, half smoothness)
{
    half3 shifted = SafeNormalize(tangent + normal * shift);
    float dotTH = dot(shifted, halfVector);
    float sinTH = sqrt(saturate(1.0 - dotTH * dotTH));
    float exponent = exp2(lerp(3.0, 10.0, smoothness));
    return (half)(pow(max(sinTH, 0.0001), exponent) * smoothstep(-1.0, 0.0, dotTH));
}
half3 HairLight(Light light, half3 n, half3 t, half3 v, half3 albedo, half depth, half strandShift)
{
    half3 l = light.direction;
    half attenuation = light.distanceAttenuation * light.shadowAttenuation;
    half3 h = SafeNormalize(l + v);
    half wrap = saturate((dot(n,l) + _DiffuseWrap) / (1.0h + _DiffuseWrap));
    half fiberDiffuse = sqrt(saturate(1.0h - dot(t,l) * dot(t,l)));
    half diffuse = lerp(wrap, fiberDiffuse * (0.35h + 0.65h * wrap), 0.6h);
    half shiftNoise = (depth - 0.5h) * 0.08h + strandShift;
    half primary = HairLobe(t,n,h,_SpecularShift + shiftNoise,_Smoothness);
    half secondary = HairLobe(t,n,h,_SecondaryShift + shiftNoise,_SecondarySmoothness);
    half3 specular = (_SpecularColor.rgb * primary * _SpecularStrength +
                     _SecondaryColor.rgb * secondary * _SecondaryStrength) * (0.25h + 0.75h * wrap);
    half scatter = pow(saturate(dot(-l,v)), 5.0h) * _Transmission * saturate(1.0h - wrap * 0.6h);
    return (albedo * diffuse + specular + albedo * _TransmissionColor.rgb * scatter) * light.color * attenuation;
}
half3 HairIdColor(half value)
{
    return 0.25h + 0.75h * saturate(abs(frac(value + half3(0,0.333333h,0.666667h)) * 6.0h - 3.0h) - 1.0h);
}
half4 HairFragment(HairVaryings input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    half4 atlas = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
    half alpha = HairClip(HairAlpha(input, atlas.a), input);
    half3 n = HairNormal(input, IS_FRONT_VFACE(facing, 1.0h, -1.0h));
    half3 t = SafeNormalize(input.strandWS - n * dot(n,input.strandWS));
    // Uniform branches, as for _UseDepthMap: unused maps cost no fetch. Mid-grey is "no root, no ID offset".
    half4 strandMap = half4(0.5h, 0.5h, 0.5h, 1.0h);
    if (_RootDarkening > 0 || _StrandIdColor > 0 || _StrandIdShift > 0 || _DebugView > 5.5h)
        strandMap = SAMPLE_TEXTURE2D(_StrandIdMap, sampler_StrandIdMap, input.uv);
    half2 flow = half2(0.0h, 1.0h);
    if (_FlowStrength > 0 || _DebugView > 6.5h)
        flow = SAMPLE_TEXTURE2D(_FlowMap, sampler_FlowMap, input.uv).rg * 2.0h - 1.0h;
    t = HairFlowTangent(input, n, t, flow);
    half strandId = strandMap.g * 2.0h - 1.0h;
    // Only the upper half of R marks roots, so a mid-grey (or missing) map never darkens.
    half rootMask = saturate(strandMap.r * 2.0h - 1.0h);
    half strandShift = strandId * _StrandIdShift;
    half3 v = GetWorldSpaceNormalizeViewDir(input.positionWS);
    half along = HairRootTipBlend(input);
    half depth = atlas.r;
    if (_UseDepthMap > 0.5h) depth = SAMPLE_TEXTURE2D(_DepthMap, sampler_DepthMap, input.uv).r;
    half3 albedo = lerp(_RootColor.rgb, _TipColor.rgb, along) * _BaseColor.rgb;
    albedo *= 1.0h - rootMask * saturate(_RootDarkening);
    albedo *= lerp(1.0h.xxx, atlas.rgb, _TextureColor);
    albedo *= lerp(1.0h, lerp(0.08h,1.0h,depth), _DepthInfluence);
    albedo *= lerp(1.0h, SAMPLE_TEXTURE2D(_OcclusionMap,sampler_OcclusionMap,input.uv).r, _OcclusionStrength);
    albedo *= max(0.05h, 1.0h + (input.data.y * 2.0h - 1.0h) * _StrandVariation + (input.data.z * 2.0h - 1.0h) * _ClumpVariation);
    albedo *= max(0.05h, 1.0h + strandId * _StrandIdColor);
    albedo *= lerp(1.0h.xxx,input.color.rgb,_VertexColorInfluence);
    InputData inputData = (InputData)0;
    inputData.positionWS = input.positionWS;
    inputData.normalWS = n;
    inputData.viewDirectionWS = v;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
    inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
    half3 color = max(0.0h.xxx, SampleSH(n)) * albedo * _AmbientStrength;
    Light mainLight = GetMainLight(inputData.shadowCoord, input.positionWS, half4(1,1,1,1));
    color += HairLight(mainLight,n,t,v,albedo,depth,strandShift);
    #if defined(_ADDITIONAL_LIGHTS)
        #if USE_CLUSTER_LIGHT_LOOP
            UNITY_LOOP for (uint lightIndex = 0u; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
            {
                CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                Light light = GetAdditionalLight(lightIndex, input.positionWS, half4(1,1,1,1));
                color += HairLight(light,n,t,v,albedo,depth,strandShift);
            }
        #endif
        uint pixelLightCount = GetAdditionalLightsCount();
        LIGHT_LOOP_BEGIN(pixelLightCount)
            Light light = GetAdditionalLight(lightIndex, input.positionWS, half4(1,1,1,1));
            color += HairLight(light,n,t,v,albedo,depth,strandShift);
        LIGHT_LOOP_END
    #endif
    #if defined(_SCREEN_SPACE_OCCLUSION)
        AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV);
        color *= ao.indirectAmbientOcclusion;
    #endif
    if (_DebugView > 0.5h)
    {
        if (_DebugView < 1.5h) color = lerp(half3(0.1h,0.2h,1),half3(1,0.2h,0.1h),input.data.x);
        else if (_DebugView < 2.5h) color = HairIdColor(input.data.z);
        else if (_DebugView < 3.5h) color = HairIdColor(input.data.y);
        else if (_DebugView < 4.5h) color = input.data.www;
        else if (_DebugView < 5.5h) color = n * 0.5h + 0.5h;
        else if (_DebugView < 6.5h) color = half3(rootMask, strandMap.g, 0.0h);
        else color = half3(flow * 0.5h + 0.5h, 0.0h);
    }
    return half4(MixFog(color,input.fog), alpha);
}

float3 _LightDirection, _LightPosition;
HairVaryings HairShadowVertex(HairAttributes input)
{
    HairVaryings output = HairVertex(input);
    #if _CASTING_PUNCTUAL_LIGHT_SHADOW
        float3 lightDirectionWS = normalize(_LightPosition - output.positionWS);
    #else
        float3 lightDirectionWS = _LightDirection;
    #endif
    // Flip the normal toward the light on backfaces to avoid two-sided normal-bias acne.
    float3 normal = normalize(output.normalWS);
    normal *= dot(normal, lightDirectionWS) < 0 ? -1 : 1;
    output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(output.positionWS, normal, lightDirectionWS)));
    return output;
}
half4 HairShadowFragment(HairVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    half alpha = HairAlpha(input, SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,input.uv).a);
    #if defined(UMA_HAIR_ALPHA_BLEND)
        alpha *= _Coverage;
        clip(alpha - max(_ShadowCutoff, 0.0001h));
    #else
    if (_DitheredOpacity > 0.5h)
        HairSoftCoverage(SharpenAlphaStrict(alpha, max(_ShadowCutoff, 0.0001h)), input);
    else clip(alpha - max(_ShadowCutoff, 0.0001h));
    #endif
    return 0;
}
half4 HairDepthFragment(HairVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    half alpha = HairClip(HairAlpha(input, SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,input.uv).a), input);
    return half4(input.positionCS.zzz, alpha);
}
half4 HairDepthNormalsFragment(HairVaryings input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    half alpha = HairClip(HairAlpha(input, SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,input.uv).a), input);
    float3 n = HairNormal(input, IS_FRONT_VFACE(facing,1.0h,-1.0h));
    #if defined(_GBUFFER_NORMALS_OCT)
        float2 oct = PackNormalOctQuadEncode(n) * 0.5 + 0.5;
        return half4(PackFloat2To888(saturate(oct)),alpha);
    #else
        return half4(n,alpha);
    #endif
}
#endif
