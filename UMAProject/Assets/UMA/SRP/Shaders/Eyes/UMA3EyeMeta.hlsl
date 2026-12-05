#ifndef UMA_EYE_IRIS_META
#define UMA_EYE_IRIS_META
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MetaInput.hlsl"
struct EyeMetaAttributes
{
    float4 positionOS : POSITION;
    float2 uv : TEXCOORD0;
    float2 lightmapUV : TEXCOORD1;
    float2 dynamicUV : TEXCOORD2;
};
struct EyeMetaVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    #ifdef EDITOR_VISUALIZATION
    float2 vizUV : TEXCOORD1;
    float4 lightCoord : TEXCOORD2;
    #endif
};
EyeMetaVaryings EyeMetaVertex(EyeMetaAttributes v)
{
    EyeMetaVaryings o = (EyeMetaVaryings)0;
    o.positionCS = UnityMetaVertexPosition(v.positionOS.xyz, v.lightmapUV, v.dynamicUV);
    o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
    #ifdef EDITOR_VISUALIZATION
    UnityEditorVizData(v.positionOS.xyz, v.uv, v.lightmapUV, v.dynamicUV, o.vizUV, o.lightCoord);
    #endif
    return o;
}
half4 EyeMetaFragment(EyeMetaVaryings v) : SV_Target
{
    MetaInput meta = (MetaInput)0;
    meta.Albedo = SampleEye(v.uv).albedo;
    #ifdef EDITOR_VISUALIZATION
    meta.VizUV = v.vizUV;
    meta.LightCoord = v.lightCoord;
    #endif
    return UnityMetaFragment(meta);
}
#endif
