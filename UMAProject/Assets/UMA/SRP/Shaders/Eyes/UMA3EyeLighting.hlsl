#ifndef UMA_EYE_IRIS_LIGHTING
#define UMA_EYE_IRIS_LIGHTING
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"

struct EyeAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv : TEXCOORD0;
    float2 lightmapUV : TEXCOORD1;
    float2 dynamicUV : TEXCOORD2;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};
struct EyeVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    half3 normalWS : TEXCOORD2;
    half4 tangentWS : TEXCOORD3;
    half4 fogAndLight : TEXCOORD4;
    DECLARE_LIGHTMAP_OR_SH(lightmapUV, vertexSH, 5);
    #ifdef DYNAMICLIGHTMAP_ON
    float2 dynamicUV : TEXCOORD6;
    #endif
    #ifdef USE_APV_PROBE_OCCLUSION
    float4 probeOcclusion : TEXCOORD7;
    #endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};
EyeVaryings EyeVertex(EyeAttributes v)
{
    EyeVaryings o = (EyeVaryings)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_TRANSFER_INSTANCE_ID(v, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
    VertexNormalInputs n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
    o.positionCS = p.positionCS; o.positionWS = p.positionWS;
    o.normalWS = n.normalWS;
    o.tangentWS = half4(n.tangentWS, v.tangentOS.w * GetOddNegativeScale());
    o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
    o.fogAndLight = half4(ComputeFogFactor(p.positionCS.z), VertexLighting(p.positionWS, n.normalWS));
    OUTPUT_LIGHTMAP_UV(v.lightmapUV, unity_LightmapST, o.lightmapUV);
    #ifdef DYNAMICLIGHTMAP_ON
    o.dynamicUV = v.dynamicUV * unity_DynamicLightmapST.xy + unity_DynamicLightmapST.zw;
    #endif
    OUTPUT_SH4(p.positionWS, n.normalWS, GetWorldSpaceNormalizeViewDir(p.positionWS), o.vertexSH, o.probeOcclusion);
    return o;
}
InputData EyeInput(EyeVaryings v, half3 normalTS)
{
    InputData d = (InputData)0;
    d.positionWS = v.positionWS;
    half3 bitangent = v.tangentWS.w * cross(v.normalWS, v.tangentWS.xyz);
    d.tangentToWorld = half3x3(v.tangentWS.xyz, bitangent, v.normalWS);
    d.normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, d.tangentToWorld));
    d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(v.positionWS);
    #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
    d.shadowCoord = ComputeScreenPos(TransformWorldToHClip(v.positionWS));
    #else
    d.shadowCoord = TransformWorldToShadowCoord(v.positionWS);
    #endif
    d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(v.positionCS);
    d.fogCoord = InitializeInputDataFog(float4(v.positionWS,1), v.fogAndLight.x);
    d.vertexLighting = v.fogAndLight.yzw;
    #if defined(DYNAMICLIGHTMAP_ON)
    d.bakedGI = SAMPLE_GI(v.lightmapUV, v.dynamicUV, v.vertexSH, d.normalWS);
    d.shadowMask = SAMPLE_SHADOWMASK(v.lightmapUV);
    #elif !defined(LIGHTMAP_ON) && (defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2))
    d.bakedGI = SAMPLE_GI(v.vertexSH, GetAbsolutePositionWS(v.positionWS), d.normalWS,
        d.viewDirectionWS, v.positionCS.xy, v.probeOcclusion, d.shadowMask);
    #else
    d.bakedGI = SAMPLE_GI(v.lightmapUV, v.vertexSH, d.normalWS);
    d.shadowMask = SAMPLE_SHADOWMASK(v.lightmapUV);
    #endif
    return d;
}

void EyeFragment(EyeVaryings v, out half4 color : SV_Target0
    #ifdef _WRITE_RENDERING_LAYERS
    , out uint renderingLayers : SV_Target1
    #endif
)
{
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
    #ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(v.positionCS);
    #endif
    EyeSurface eye = SampleEye(v.uv);
    SurfaceData surface = EyeSurfaceData(eye);
    InputData inputData = EyeInput(v, surface.normalTS);
    #if defined(_DBUFFER)
    ApplyDecalToSurfaceData(v.positionCS, surface, inputData);
    #endif
    color = UniversalFragmentPBR(inputData, surface);
    color.rgb = MixFog(color.rgb, inputData.fogCoord);
    if (_EyeDebug > 0.5 && _EyeDebug < 1.5) color.rgb = eye.albedo;
    if (_EyeDebug > 1.5 && _EyeDebug < 2.5) color.rgb = eye.irisMask.xxx;
    if (_EyeDebug > 2.5) color.rgb = eye.weights;
    color.a = 1;
    #ifdef _WRITE_RENDERING_LAYERS
    renderingLayers = EncodeMeshRenderingLayer();
    #endif
}

void EyeDepthNormals(EyeVaryings v, out half4 normal : SV_Target0
    #ifdef _WRITE_RENDERING_LAYERS
    , out uint renderingLayers : SV_Target1
    #endif
)
{
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
    #ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(v.positionCS);
    #endif
    InputData d = EyeInput(v, SampleNormal(v.uv, TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), _BumpScale));
    #ifdef _GBUFFER_NORMALS_OCT
    normal = half4(PackFloat2To888(saturate(PackNormalOctQuadEncode(d.normalWS) * 0.5 + 0.5)), 0);
    #else
    normal = half4(d.normalWS, 0);
    #endif
    #ifdef _WRITE_RENDERING_LAYERS
    renderingLayers = EncodeMeshRenderingLayer();
    #endif
}
#endif
