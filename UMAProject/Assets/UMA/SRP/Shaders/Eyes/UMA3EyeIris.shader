Shader "UMA/URP/Eye Iris"
{
    Properties
    {
        [Header(UMA Texture Inputs)]
        [MainTexture] _BaseMap("Eye Base - Overlay 0", 2D) = "white" {}
        [NoScaleOffset] _BaseMap1("Iris - Overlay 1 - RGB Fibres A Iris Area", 2D) = "black" {}
        [Normal][NoScaleOffset] _BumpMap("Eye Normal", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0,2)) = 1
        [Header(Set By UMA From The Recipe)]
        _OverlayCount("Overlay Count", Float) = 1
        _Tint0_0("Eye Base Colour (Sclera)", Color) = (1,1,1,1)
        _Add0_0("Eye Base Additive", Color) = (0,0,0,0)
        [MainColor] _Tint1_0("Iris Colour (Eyes)", Color) = (1,1,1,1)
        _Add1_0("Iris Additive", Color) = (0,0,0,0)
        _UV_Offset1("Iris Rectangle - X Y Width Height", Vector) = (0,0,1,1)
        [Header(Iris Colour Set   Alpha Is The Amount)]
        _IrisInnerColor("Inner Colour - Around The Pupil", Color) = (1,1,1,0)
        _IrisRingColor("Ring Colour - Collarette", Color) = (1,1,1,0)
        _IrisLimbalColor("Outer Ring Colour - Limbal", Color) = (0,0,0,0)
        [Header(Iris Pattern)]
        [Enum(UMA.UMAIrisPattern)] _IrisPattern("Pattern", Float) = 2
        _IrisSeed("Variation Seed", Range(0,10)) = 0
        _IrisFibreInfluence("Follow Texture Fibres", Range(0,1)) = 0.35
        [Header(Custom Pattern   Used When Pattern Is Custom)]
        _IrisBlendPosition("Inner Colour Reach", Range(0,1)) = 0.42
        _IrisBlendSoftness("Inner Colour Softness", Range(0,1)) = 0.4
        _IrisStreaks("Radial Streaks", Range(0,3)) = 0.9
        _IrisRingPosition("Ring Position", Range(0,1)) = 0.25
        _IrisRingWidth("Ring Width", Range(0,0.5)) = 0.1
        _IrisRingIrregularity("Ring Irregularity", Range(0,1)) = 0.6
        _IrisLimbalWidth("Outer Ring Width", Range(0,0.6)) = 0.16
        _IrisLimbalSoftness("Outer Ring Softness", Range(0,1)) = 0.8
        [Header(Iris Texture Layout)]
        _IrisRadii("X Pupil Radius  Y Iris Radius  Z W Centre - In Iris Texture UV", Vector) = (0.0469,0.1672,0.5,0.5)
        [Header(Eye Socket Shading   Distances In Iris Radii)]
        _EyeSocketShade("Socket Shade - Toward The Corners", Range(0,1)) = 0.8
        _EyeSocketShadeStart("Socket Shade Start", Range(0,3)) = 0.8
        _EyeSocketShadeEnd("Socket Shade Full", Range(0,4)) = 1.7
        _EyeLidShade("Upper Lid Shade", Range(0,1)) = 0.5
        _EyeLowerLidShade("Lower Lid Shade", Range(0,1)) = 0.35
        [Header(Surface)]
        _SpecColor("Specular Colour", Color) = (0.2,0.2,0.2,1)
        _Smoothness("Smoothness", Range(0,1)) = 0
        [Header(Diagnostics)]
        [Enum(Shaded,0,Albedo,1,Iris Area,2,Colour Zones,3)] _EyeDebug("View", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        HLSLINCLUDE
        #define _NORMALMAP 1
        #define _SPECULAR_SETUP 1
        #include "UMA3EyeInput.hlsl"
        ENDHLSL
        Pass
        {
            Name "ForwardEye"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex EyeVertex
            #pragma fragment EyeFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "UMA3EyeLighting.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex EyeVertex
            #pragma fragment EyeDepthNormals
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "UMA3EyeLighting.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "Meta"
            Tags { "LightMode"="Meta" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex EyeMetaVertex
            #pragma fragment EyeMetaFragment
            #pragma shader_feature EDITOR_VISUALIZATION
            #include "UMA3EyeMeta.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode"="MotionVectors" }
            ColorMask RG
            HLSLPROGRAM
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local_vertex _ADD_PRECOMPUTED_VELOCITY
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ObjectMotionVectors.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "XRMotionVectors"
            Tags { "LightMode"="XRMotionVectors" }
            ColorMask RGBA
            Stencil { WriteMask 1 Ref 1 Comp Always Pass Replace }
            HLSLPROGRAM
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local_vertex _ADD_PRECOMPUTED_VELOCITY
            #define APPLICATION_SPACE_WARP_MOTION 1
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ObjectMotionVectors.hlsl"
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
