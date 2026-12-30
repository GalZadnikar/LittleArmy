Shader "LittleSoilders/HordeHouse"
{
    // A house in one piece: a picture times the colour of the corner, light worked out per vertex like in HordeCrowd.
    // The alpha of the vertex colour is light of its own: windows with somebody at home. With _DAMAGE_ON cracks spread over the
    // walls, the lights go out and dust creeps up from the ground.
    Properties
    {
        [NoScaleOffset] _BaseMap ("Picture", 2D) = "white" {}
        [NoScaleOffset] _Cracks ("Cracks: red = how far from one, green = when it opens", 2D) = "white" {}
        _Bright ("Brightness", Float) = 1
        _Dust ("Dust", Color) = (0.6,0.56,0.5,1)
        _Damage ("Damage, only with _DAMAGE_ON", Range(0,1)) = 0
        _Fade ("See-through, only with _FADE_ON", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Dust;
            half _Bright;
            half _Damage;
            half _Fade;
        CBUFFER_END

        // see-through without blending: leaves out more and more pixels in a fixed 4 x 4 pattern
        void Dither(float4 pixel)
        {
            #if defined(_FADE_ON)
            const float4x4 pattern = float4x4(1, 9, 3, 11, 13, 5, 15, 7, 4, 12, 2, 10, 16, 8, 14, 6) / 17.0;
            uint2 c = uint2(pixel.xy) & 3;
            clip(pattern[c.y][c.x] - _Fade);
            #endif
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local_fragment _ _FADE_ON
            #pragma multi_compile_local _ _DAMAGE_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_Cracks);  SAMPLER(sampler_Cracks);
            half4 _HordeAmbient;   // set by HordeManager

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 color : TEXCOORD1;
                #if defined(_DAMAGE_ON)
                float2 crack : TEXCOORD2;
                half4 dust : TEXCOORD3; // rgb = its colour in this light, a = how much of it
                #endif
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                half3 n = normalize(mul((float3x3)GetObjectToWorldMatrix(), v.normalOS));
                half3 light = _MainLightColor.rgb * saturate(dot(n, _MainLightPosition.xyz)) + _HordeAmbient.rgb;
                half own = v.color.a;
                #if defined(_DAMAGE_ON)
                own *= saturate(1.6 - _Damage * 2.4);
                float3 p = v.positionOS.xyz, a = abs(v.normalOS);
                o.crack = (a.y > 0.7 ? p.xz : (a.x > a.z ? p.zy : p.xy)) * 0.13;
                o.dust = half4(_Dust.rgb * light, saturate(_Damage * 1.3 - p.y * 0.13) * 0.6);
                #endif
                o.uv = v.uv;
                o.color = v.color.rgb * lerp(light * _Bright, half3(1.25, 1.25, 1.25), own);
                o.positionCS = TransformWorldToHClip(ws);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                Dither(i.positionCS);
                half3 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * i.color;
                #if defined(_DAMAGE_ON)
                half2 k = SAMPLE_TEXTURE2D(_Cracks, sampler_Cracks, i.crack).rg;
                half open = saturate((_Damage * 1.15 - k.g) * 2.5);
                c = lerp(c, i.dust.rgb, i.dust.a);
                c *= 1.0 - 0.8 * saturate(open * 3.0) * (1.0 - smoothstep(0.01 + 0.04 * open, 0.04 + 0.06 * open, k.r));
                #endif
                return half4(c, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            float4 vert(Attributes v) : SV_POSITION
            {
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float3 n = normalize(mul((float3x3)GetObjectToWorldMatrix(), v.normalOS));
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, n, _LightDirection));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return cs;
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local_fragment _ _FADE_ON
            struct Attributes { float4 positionOS : POSITION; };
            float4 vert(Attributes v) : SV_POSITION { return TransformObjectToHClip(v.positionOS.xyz); }
            half4 frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                Dither(positionCS);
                return 0;
            }
            ENDHLSL
        }
    }
}
