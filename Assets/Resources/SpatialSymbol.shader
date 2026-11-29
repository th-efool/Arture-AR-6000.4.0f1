// Unlit symbol / leader-line / ghost-hand shader for the spatial presenter (URP).
// Pass "Occluded" draws the parts hidden behind the machine faintly (ZTest Greater), so an arrow on an internal part
// is still findable; pass "Visible" draws the unoccluded parts normally. Colour = vertex colour * _Color. No bloom/glow.
Shader "Arture/SpatialSymbol"
{
    Properties
    {
        _Color("Tint", Color) = (1, 1, 1, 1)
        _OccludedAlpha("Occluded Alpha", Range(0, 1)) = 0.3
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+20" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half _OccludedAlpha;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            half4 color : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            half4 color : COLOR;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings vert(Attributes v)
        {
            Varyings o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
            o.color = v.color * _Color;
            return o;
        }

        half4 fragVisible(Varyings i) : SV_Target { return i.color; }
        half4 fragOccluded(Varyings i) : SV_Target { return half4(i.color.rgb, i.color.a * _OccludedAlpha); }
        ENDHLSL

        Pass
        {
            Name "Occluded"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            ZTest Greater
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragOccluded
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "Visible"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragVisible
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }

    FallBack Off
}
