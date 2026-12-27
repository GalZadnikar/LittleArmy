// Carvable wall (CarvableBlock). The mesh carries per-vertex data in COLOR:
//   r = cut (1 on faces and edges that were bitten out, 0 on the original outside)
//   g = burn (explosion scorch)
//   b = 1 on the top face, 0 on the sides
// Original sides get a brick pattern, cut faces show the rough inside of the wall,
// and the top gets a darker chipped rim along every bite.
Shader "LittleSoilders/Carvable"
{
    Properties
    {
        [Header(Outside)]
        _TopColor ("Top Color", Color) = (0.86, 0.87, 0.89, 1)
        _SideColor ("Brick Color", Color) = (0.72, 0.74, 0.78, 1)
        _SideColor2 ("Brick Color 2", Color) = (0.64, 0.66, 0.71, 1)
        _MortarColor ("Mortar Color", Color) = (0.48, 0.50, 0.54, 1)
        _BrickSize ("Brick Size (x = length, y = height)", Vector) = (0.8, 0.3, 0, 0)
        _MortarWidth ("Mortar Width (m)", Float) = 0.035
        [Header(Inside)]
        _CutColor ("Cut Color", Color) = (0.42, 0.40, 0.42, 1)
        _CutColor2 ("Cut Color 2", Color) = (0.33, 0.31, 0.34, 1)
        _EdgeColor ("Chipped Rim Color (a = strength)", Color) = (0.30, 0.29, 0.32, 0.8)
        _ScorchColor ("Scorch Color (a = strength)", Color) = (0.09, 0.08, 0.08, 0.8)
        _ShadowTint ("Shadow Tint", Color) = (0.55, 0.60, 0.75, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _TopColor;
            half4 _SideColor;
            half4 _SideColor2;
            half4 _MortarColor;
            half4 _CutColor;
            half4 _CutColor2;
            half4 _EdgeColor;
            half4 _ScorchColor;
            half4 _ShadowTint;
            float4 _BrickSize;
            float _MortarWidth;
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

            float4 _LS_FlashPos;
            float4 _LS_FlashColor;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                half fogFactor : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                half3 normalOS : TEXCOORD4;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionWS = positionWS;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                o.positionOS = v.positionOS.xyz;
                o.normalOS = v.normalOS;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                half cut = i.color.r;
                half burn = i.color.g;
                half top = i.color.b;

                // bricks in the wall's own space, so they stay put when the wall is rotated in the level
                half3 no = normalize(i.normalOS + half3(0, 0.0001, 0));
                float u = abs(no.x) > abs(no.z) ? i.positionOS.z : i.positionOS.x;
                float v = i.positionOS.y;
                float row = floor(v / _BrickSize.y);
                float uu = u / _BrickSize.x + frac(row * 0.5);
                float2 f = float2(frac(uu), frac(v / _BrickSize.y));
                float2 w = float2(_MortarWidth / _BrickSize.x, _MortarWidth / _BrickSize.y);
                float2 aa = max(fwidth(float2(uu, v / _BrickSize.y)), 0.0005);
                half2 inBrick = smoothstep(w - aa, w + aa, f) * (1.0 - smoothstep(1.0 - aa, 1.0, f));
                half mortar = 1.0 - inBrick.x * inBrick.y;
                half tint = frac(sin((floor(uu) + row * 13.7) * 12.9898) * 43758.5453);
                half3 brick = lerp(_SideColor.rgb, _SideColor2.rgb, tint);
                brick = lerp(brick, _MortarColor.rgb, mortar);

                // rough inside
                half strata = 0.5 + 0.5 * sin(v * 23.0 + sin(u * 3.1) * 1.6 + sin(i.positionOS.x * 5.3 + i.positionOS.z * 4.1));
                half3 inner = lerp(_CutColor.rgb, _CutColor2.rgb, smoothstep(0.3, 0.7, strata));

                half3 side = lerp(brick, inner, smoothstep(0.3, 0.7, cut));
                // darker toward the ground, so walls sit in the scene
                side *= lerp(0.82, 1.0, saturate(v / 0.6));

                half3 topColor = _TopColor.rgb;
                topColor = lerp(topColor, _EdgeColor.rgb, smoothstep(0.15, 0.85, cut) * _EdgeColor.a);

                half3 albedo = lerp(side, topColor, top);
                albedo = lerp(albedo, _ScorchColor.rgb, burn * _ScorchColor.a);

                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord = ComputeScreenPos(TransformWorldToHClip(i.positionWS));
                #else
                    float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                #endif
                Light mainLight = GetMainLight(shadowCoord);
                half ndl = saturate(dot(n, mainLight.direction));
                half lit = ndl * mainLight.shadowAttenuation;
                half3 ambient = SampleSH(n);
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
