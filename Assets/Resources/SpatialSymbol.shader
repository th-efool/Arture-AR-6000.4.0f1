// Unlit symbol / leader-line / ghost-hand shader for the spatial presenter (URP).
// Pass "Occluded" draws the parts hidden behind the machine faintly (ZTest Greater), so an arrow on an internal part
// is still findable; pass "Visible" draws the unoccluded parts normally.
// Colour = vertex colour (sRGB, converted to linear in linear projects) * _Color, with a soft facing-ratio shade so
// 3D shapes read as solid without lights or bloom. _Ghost > 0 turns on a rim-lit translucent "ghost" look (coach hand).
Shader "Arture/SpatialSymbol"
{
    Properties
    {
        _Color("Tint", Color) = (1, 1, 1, 1)
        _OccludedAlpha("Occluded Alpha", Range(0, 1)) = 0.3
        _Shade("Facing Shade", Range(0, 1)) = 0.3
        _Ghost("Ghost Rim", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+20" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half _OccludedAlpha;
            half _Shade;
            half _Ghost;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            half4 color : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            half4 color : COLOR;
            float3 normalWS : TEXCOORD0;
            float3 viewWS : TEXCOORD1;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings vert(Attributes v)
        {
            Varyings o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
            o.positionCS = TransformWorldToHClip(posWS);
            o.normalWS = TransformObjectToWorldNormal(v.normalOS);
            o.viewWS = GetWorldSpaceViewDir(posWS);
            half4 c = v.color;
            #if !defined(UNITY_COLORSPACE_GAMMA)
            c.rgb = SRGBToLinear(c.rgb);
            #endif
            o.color = c * _Color;
            return o;
        }

        half4 Shade(Varyings i)
        {
            float3 v = normalize(i.viewWS);
            float nl = dot(i.normalWS, i.normalWS);
            // Cull Off: both sides shade alike. Line renderers carry no normals: treat them as facing.
            half facing = nl < 1e-6 ? 1.0h : (half)abs(dot(i.normalWS * rsqrt(nl), v));
            half4 c = i.color;
            c.rgb *= lerp(1.0h - _Shade, 1.0h, facing);
            if (_Ghost > 0)
            {
                half rim = pow(1.0h - facing, 2.2h);
                c.rgb = lerp(c.rgb, half3(1, 1, 1), rim * 0.6h * _Ghost);
                c.a *= lerp(0.28h, 1.0h, saturate(rim * 1.6h + (1.0h - _Ghost)));
            }
            return c;
        }

        half4 fragVisible(Varyings i) : SV_Target { return Shade(i); }
        half4 fragOccluded(Varyings i) : SV_Target { half4 c = Shade(i); c.a *= _OccludedAlpha; return c; }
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
