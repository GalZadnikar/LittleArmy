// Tall grass you can hide in (GrassPatch). Leaves sway, and part around the fighters the player can see.
//   uv.x = random per leaf, uv.y = height along the leaf (0 root .. 1 tip), COLOR = per-leaf brightness
Shader "LittleSoilders/Grass"
{
    Properties
    {
        _RootColor ("Root Color", Color) = (0.16, 0.42, 0.20, 1)
        _TipColor ("Tip Color", Color) = (0.50, 0.85, 0.32, 1)
        _SwayAmount ("Sway Amount (m)", Float) = 0.12
        _SwaySpeed ("Sway Speed", Float) = 1.6
        _PushAmount ("Part Around Fighters (m)", Float) = 0.75
        _PushDown ("Flatten Around Fighters", Range(0, 1)) = 0.55
        _ShadowTint ("Shadow Tint", Color) = (0.50, 0.60, 0.70, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" "RenderPipeline" = "UniversalPipeline" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _RootColor;
            half4 _TipColor;
            half4 _ShadowTint;
            float _SwayAmount;
            float _SwaySpeed;
            float _PushAmount;
            float _PushDown;
        CBUFFER_END

        // set from GrassPatch: xyz = fighter position, w = radius
        float4 _LS_GrassPushers[8];
        float _LS_GrassPusherCount;

        float3 GrassPosition(float3 positionOS, float2 uv)
        {
            float3 ws = TransformObjectToWorld(positionOS);
            float h = uv.y;
            float phase = _Time.y * _SwaySpeed + ws.x * 0.9 + ws.z * 1.3 + uv.x * 6.2831;
            ws.xz += float2(sin(phase), cos(phase * 0.8)) * (_SwayAmount * h * h);
            for (int k = 0; k < 8; k++)
            {
                float4 p = _LS_GrassPushers[k];
                float2 away = ws.xz - p.xz;
                float dist = length(away);
                float push = saturate(1.0 - dist / max(p.w, 0.01)) * step(k + 0.5, _LS_GrassPusherCount);
                ws.xz += (away / max(dist, 0.001)) * (push * _PushAmount * h);
                ws.y -= push * _PushDown * h * 1.2;
            }
            return ws;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float4 _LS_FlashPos;
            float4 _LS_FlashColor;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                half4 color : COLOR;
                half fogFactor : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = GrassPosition(v.positionOS.xyz, v.uv);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 albedo = lerp(_RootColor.rgb, _TipColor.rgb, smoothstep(0.0, 0.9, i.uv.y)) * i.color.rgb;

                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord = ComputeScreenPos(TransformWorldToHClip(i.positionWS));
                #else
                    float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                #endif
                Light mainLight = GetMainLight(shadowCoord);
                // grass is lit as if it faced straight up: soft, even, readable from the top-down camera
                half lit = saturate(mainLight.direction.y) * mainLight.shadowAttenuation;
                half3 ambient = SampleSH(half3(0, 1, 0));
                half3 lighting = mainLight.color * lit + ambient * lerp(_ShadowTint.rgb, half3(1, 1, 1), lit);

                float3 toFlash = _LS_FlashPos.xyz - i.positionWS;
                half flashAtt = saturate(1.0 - length(toFlash) / max(_LS_FlashPos.w, 0.01));
                lighting += _LS_FlashColor.rgb * flashAtt * flashAtt;

                half3 color = albedo * lighting;
                color = MixFog(color, i.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformWorldToHClip(GrassPosition(v.positionOS.xyz, v.uv));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformWorldToHClip(GrassPosition(v.positionOS.xyz, v.uv));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return half4(0, 1, 0, 0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
