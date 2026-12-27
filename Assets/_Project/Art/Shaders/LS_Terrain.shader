// Destructible ground. The mesh carries per-vertex data in COLOR:
//   r = how far the surface was dug below the original (1/255 = 1 cm)
//   g = scorch (burn / track marks)
//   b = solid rock (the border that cannot be carved)
//   a = signed bite field remapped to 0..1 (0.5 = the bite edge); gives the smooth round rim
// and in UV0.x a "slope band" value remapped to 0..1 (above 0.5 = on the side of a mound or of the rim).
// The top surface gets a clean prototype grid; wherever it was dug out, or wherever it is steep,
// the soil layers show through, with a darker outline along the bite edge.
Shader "LittleSoilders/Terrain"
{
    Properties
    {
        [Header(Top surface)]
        _TopColor ("Top Color", Color) = (0.80, 0.82, 0.80, 1)
        _TopColor2 ("Top Checker Color", Color) = (0.75, 0.77, 0.76, 1)
        _GridColor ("Grid Line Color (a = strength)", Color) = (0.55, 0.58, 0.58, 0.6)
        _GridSize ("Grid Size (m)", Float) = 1
        _GridWidth ("Grid Line Width (px)", Float) = 0.6
        [Header(Soil)]
        _DirtColor ("Dirt Color", Color) = (0.72, 0.47, 0.27, 1)
        _DirtDeepColor ("Deep Dirt Color", Color) = (0.40, 0.25, 0.16, 1)
        _BedrockColor ("Bedrock Color", Color) = (0.25, 0.24, 0.27, 1)
        _BedrockY ("Bedrock Height", Float) = -1.5
        _StrataScale ("Soil Layer Frequency", Float) = 9
        _EdgeColor ("Bite Edge Color (a = strength)", Color) = (0.30, 0.19, 0.12, 0.85)
        [Header(Rock and burn)]
        _RockColor ("Solid Rock Color", Color) = (0.42, 0.45, 0.50, 1)
        _ScorchColor ("Scorch Color (a = strength)", Color) = (0.10, 0.08, 0.07, 0.75)
        _ShadowTint ("Shadow Tint", Color) = (0.55, 0.60, 0.75, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _TopColor;
            half4 _TopColor2;
            half4 _GridColor;
            half4 _DirtColor;
            half4 _DirtDeepColor;
            half4 _BedrockColor;
            half4 _EdgeColor;
            half4 _RockColor;
            half4 _ScorchColor;
            half4 _ShadowTint;
            float _GridSize;
            float _GridWidth;
            float _BedrockY;
            float _StrataScale;
        CBUFFER_END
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

            // set from GameFeel: explosion flash
            float4 _LS_FlashPos;   // xyz = position, w = range
            float4 _LS_FlashColor; // rgb = color * intensity
            // set from DestructibleTerrain: water / lava surface height (far below the world when off)
            float _LS_LiquidLevel;
            half4 _LS_LiquidColor; // shoreline color
            half4 _LS_LiquidGlow;  // light the liquid throws on the pit walls (lava)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                half fogFactor : TEXCOORD2;
                float side : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionWS = positionWS;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                o.side = v.uv.x * 2.0 - 1.0;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                float carve = i.color.r * 2.55;
                float bite = i.color.a * 2.0 - 1.0;
                float biteAA = max(fwidth(bite), 0.002);
                half scorch = i.color.g;
                half rock = i.color.b;

                // prototype grid on the untouched top
                float2 gp = i.positionWS.xz / max(_GridSize, 0.01);
                float2 gd = abs(frac(gp - 0.5) - 0.5) / max(fwidth(gp), 0.0001);
                half gridLine = 1.0 - smoothstep(_GridWidth, _GridWidth + 1.0, min(gd.x, gd.y));
                float2 big = floor(gp * 0.5);
                half checker = frac((big.x + big.y) * 0.5) * 2.0;
                half3 top = lerp(_TopColor.rgb, _TopColor2.rgb, checker);
                top = lerp(top, _GridColor.rgb, gridLine * _GridColor.a);

                float sideAA = max(fwidth(i.side), 0.002);
                half slopeMask = smoothstep(0.06 - sideAA, 0.06 + sideAA, i.side);
                half carveMask = smoothstep(0.03 - biteAA, 0.03 + biteAA, bite);
                half dirtMask = saturate(max(slopeMask, carveMask));

                // soil: lighter near the surface, darker deep down, with wavy layers
                half depthT = saturate(carve / 1.7);
                half wobble = sin(i.positionWS.x * 1.7) * 0.5 + sin(i.positionWS.z * 1.3) * 0.5;
                half strata = 0.5 + 0.5 * sin(i.positionWS.y * _StrataScale + wobble);
                half3 dirt = lerp(_DirtColor.rgb, _DirtDeepColor.rgb, depthT);
                dirt *= lerp(0.86, 1.08, smoothstep(0.35, 0.65, strata));
                half bed = 1.0 - smoothstep(_BedrockY + 0.03, _BedrockY + 0.3, i.positionWS.y);
                dirt = lerp(dirt, _BedrockColor.rgb, bed);

                half3 albedo = lerp(top, dirt, dirtMask);

                // dark outline where the top surface ends
                half edgeBand = carveMask * (1.0 - smoothstep(0.10, 0.20, bite));
                half sideBand = slopeMask * (1.0 - smoothstep(0.14, 0.34, i.side)) * (1.0 - carveMask);
                albedo = lerp(albedo, _EdgeColor.rgb, max(edgeBand, sideBand * 0.55) * _EdgeColor.a);

                half3 rockColor = lerp(_RockColor.rgb, _RockColor.rgb * 0.72, slopeMask);
                rockColor = lerp(rockColor, rockColor * 0.9, gridLine * 0.6);
                albedo = lerp(albedo, rockColor, rock);

                albedo = lerp(albedo, _ScorchColor.rgb, scorch * _ScorchColor.a);

                // water / lava: darker wet ground below the surface and a bright line where it meets the bank
                float below = _LS_LiquidLevel - i.positionWS.y;
                albedo = lerp(albedo, albedo * half3(0.5, 0.55, 0.62), saturate(below * 4.0) * 0.7);
                half shore = 1.0 - smoothstep(0.015, 0.075, abs(below));
                albedo = lerp(albedo, _LS_LiquidColor.rgb, shore * 0.85);

                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord = ComputeScreenPos(TransformWorldToHClip(i.positionWS));
                #else
                    float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                #endif
                Light mainLight = GetMainLight(shadowCoord);
                half ndl = saturate(dot(n, mainLight.direction));
                half lit = ndl * mainLight.shadowAttenuation;
                half3 ambient = SampleSH(n);
                half3 direct = mainLight.color * lit;
                // keep shadows a little cool and never fully black
                half3 lighting = direct + ambient * lerp(_ShadowTint.rgb, half3(1, 1, 1), lit);

                float3 toFlash = _LS_FlashPos.xyz - i.positionWS;
                half flashAtt = saturate(1.0 - length(toFlash) / max(_LS_FlashPos.w, 0.01));
                lighting += _LS_FlashColor.rgb * flashAtt * flashAtt;
                half liquidGlow = saturate(1.0 + below / 1.3) * step(below, 0.1);
                lighting += _LS_LiquidGlow.rgb * liquidGlow * liquidGlow;

                half3 color = albedo * lighting;
                color = MixFog(color, i.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = positionCS;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return 0;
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
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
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
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return half4(normalize(i.normalWS), 0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
