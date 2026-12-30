Shader "LittleSoilders/HordeCrowd"
{
    // The whole crowd: zombies, people, cars, buildings, puffs, blob shadows. Light is worked out per vertex, so a pixel costs almost nothing
    // on a phone. The vertex colour picks the material colour: red = base, green = skin, blue = dark.
    Properties
    {
        _BaseColor ("Clothes", Color) = (1,1,1,1)
        _SkinColor ("Skin", Color) = (1,1,1,1)
        _DarkColor ("Dark", Color) = (0.1,0.1,0.1,1)
        _Glow ("Own light", Range(0,1)) = 0
        _Fade ("See-through, only with _FADE_ON", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _SkinColor;
            half4 _DarkColor;
            half _Glow;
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
            #pragma multi_compile_instancing
            #pragma multi_compile_local_fragment _ _FADE_ON
            #pragma instancing_options assumeuniformscaling
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half4 _HordeAmbient;   // set by HordeManager
            float4 _HordeGlow;     // xyz = the leader, w = strength

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; half3 color : COLOR0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                half3 n = normalize(mul((float3x3)GetObjectToWorldMatrix(), v.normalOS));
                half3 albedo = _BaseColor.rgb * v.color.r + _SkinColor.rgb * v.color.g + _DarkColor.rgb * v.color.b;
                half3 light = _MainLightColor.rgb * saturate(dot(n, _MainLightPosition.xyz)) + _HordeAmbient.rgb;
                float3 d = _HordeGlow.xyz - ws;
                half near = saturate(1.0 - dot(d, d) / 30.0);
                light += half3(0.25, 1.0, 0.4) * (near * near * _HordeGlow.w);
                o.color = albedo * lerp(light, half3(1.15, 1.15, 1.15), _Glow);
                o.positionCS = TransformWorldToHClip(ws);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                Dither(i.positionCS);
                return half4(i.color, 1);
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
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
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
            #pragma multi_compile_instancing
            #pragma multi_compile_local_fragment _ _FADE_ON
            #pragma instancing_options assumeuniformscaling
            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                return TransformObjectToHClip(v.positionOS.xyz);
            }
            half4 frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                Dither(positionCS);
                return 0;
            }
            ENDHLSL
        }
    }
}
