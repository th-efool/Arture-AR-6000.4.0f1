Shader "Arture/MachineGhost"
{
    // The "x-ray" look for machine parts that are NOT the subject: a cool, see-through blueprint tint whose
    // silhouette edges stay bright (fresnel), so the machine's shape still reads while the selected part,
    // shown in its real colours, is unmistakably the focus.
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1, 1, 1, 0.2)
        _Color("Legacy Color", Color) = (1, 1, 1, 0.2)
        _GhostTint("Ghost Tint", Color) = (0.56, 0.72, 0.9, 1)
        _RimColor("Rim Color", Color) = (0.72, 0.87, 1, 1)
        _TintAmount("Tint Amount", Range(0, 1)) = 0.62
        _FadeOpacity("Opacity", Range(0, 1)) = 0.2
        _RimPower("Rim Power", Range(0.5, 8)) = 2.6
        [HideInInspector] _ZWrite("ZWrite", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "MachineGhost"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite [_ZWrite]
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _Color;
                half4 _GhostTint;
                half4 _RimColor;
                half _TintAmount;
                half _FadeOpacity;
                half _RimPower;
                half _ZWrite;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float fog : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                ZERO_INITIALIZE(Varyings, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.viewWS = GetWorldSpaceNormalizeViewDir(posWS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                half lum = dot(albedo, half3(0.299h, 0.587h, 0.114h));
                half3 tinted = lerp(albedo, _GhostTint.rgb * (0.55h + lum * 0.7h), _TintAmount);

                float3 N = normalize(i.normalWS);
                float3 V = normalize(i.viewWS);
                Light light = GetMainLight();
                half wrap = saturate(dot(N, light.direction)) * 0.45h + 0.55h;
                half3 lit = tinted * wrap * (light.color * 0.7h + 0.3h);

                half fres = pow(1.0h - saturate(dot(N, V)), _RimPower);
                half3 rgb = lit + _RimColor.rgb * fres * 0.55h;
                half alpha = saturate(_FadeOpacity * (0.75h + 0.25h * lum) + fres * 0.38h);
                rgb = MixFog(rgb, i.fog);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
