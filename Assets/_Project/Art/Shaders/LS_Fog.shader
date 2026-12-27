// Fog of war: a thick white cloud bank painted over the finished picture.
// Two more looks since the night of 26 Dec 2026 (_LS_FogParams.w): 1 = the same clouds, see-through, 2 = no clouds, only darker.
// The dark look is the cheap one for phones: it needs no depth texture (FogOfWarFeature does not ask for one then) and no noise.
// One full-screen pass (FogOfWarFeature). For every pixel it finds the spot on the map that pixel shows (from the depth
// buffer) and looks up a small "what is clear" texture that FogOfWar keeps up to date. A second small texture of soft noise
// gives the bank its puffy edge. The noise is a picture on purpose: noise worked out in the shader (hash + fract) looks
// fine on a PC and falls apart into blocks and streaks on phones.
Shader "LittleSoilders/FogOfWar"
{
    Properties
    {
        _Color ("Fog Color", Color) = (0.95, 0.97, 1.0, 1)
        _Shade ("Shade Color (thin parts)", Color) = (0.68, 0.77, 0.9, 1)
        _Shadow ("Rim Shadow On The Ground", Color) = (0.2, 0.28, 0.42, 0.3)
        _PuffSize ("Puff Size (m)", Float) = 4.2
        _Puff ("Puffiness", Range(0, 1)) = 0.8
        _Soft ("Edge Softness", Range(0.02, 0.4)) = 0.06
        _Thin ("Thin Look: how much of the clouds is left", Range(0, 1)) = 0.62
        _Dark ("Dark Look: color, alpha = how dark", Color) = (0.03, 0.06, 0.16, 0.66)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "FogOfWar"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _Shade;
                half4 _Shadow;
                float _PuffSize;
                float _Puff;
                float _Soft;
                float _Thin;
                half4 _Dark;
            CBUFFER_END

            // set by FogOfWar every frame
            TEXTURE2D(_LS_FogMask);
            SAMPLER(sampler_LS_FogMask);
            TEXTURE2D(_LS_FogNoise);
            SAMPLER(sampler_LS_FogNoise);
            float4 _LS_FogRect;     // xy = world XZ of the mask's corner, zw = 1 / size
            float4 _LS_FogParams;   // x = how much of the fog is on (0..1), y = height of the ground, z = 1 / puffs per noise tile, w = look (0 smog, 1 thin, 2 dark)
            float4 _LS_FogDrift;    // xy = offset of the first puff layer, zw = of the second (each 0..1)
            float4 _LS_FogSize;     // xy = texels of the mask

            struct Attributes
            {
                uint vertexID : SV_VertexID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = GetFullScreenTriangleVertexPosition(v.vertexID);
                o.uv = GetFullScreenTriangleTexCoord(v.vertexID);
                return o;
            }

            float MaskTexel(float2 uv)
            {
                return SAMPLE_TEXTURE2D(_LS_FogMask, sampler_LS_FogMask, uv).r;
            }

            // The mask is small (one texel = 0.4 m). It is read with a cubic (B-spline) filter: four lookups that weigh the
            // sixteen texels around the spot, so the outline of the bank is one round curve with no corner or step at any texel.
            // (For a few hours on 26 Dec 2026 the spot inside each texel was "eased" instead; that drew every texel as a stair step.)
            float SampleMask(float2 uv)
            {
                float2 size = max(_LS_FogSize.xy, 1.0);
                float2 inv = 1.0 / size;
                float2 tc = uv * size - 0.5;
                float2 f = frac(tc);
                tc -= f;
                float2 f2 = f * f;
                float2 f3 = f2 * f;
                float2 w0 = (1.0 - 3.0 * f + 3.0 * f2 - f3) / 6.0;
                float2 w1 = (4.0 - 6.0 * f2 + 3.0 * f3) / 6.0;
                float2 w2 = (1.0 + 3.0 * f + 3.0 * f2 - 3.0 * f3) / 6.0;
                float2 w3 = f3 / 6.0;
                float2 s0 = w0 + w1;
                float2 s1 = w2 + w3;
                float2 t0 = (tc - 0.5 + w1 / s0) * inv;
                float2 t1 = (tc + 1.5 + w3 / s1) * inv;
                return (MaskTexel(float2(t0.x, t0.y)) * s0.x + MaskTexel(float2(t1.x, t0.y)) * s1.x) * s0.y
                     + (MaskTexel(float2(t0.x, t1.y)) * s0.x + MaskTexel(float2(t1.x, t1.y)) * s1.x) * s1.y;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.uv;
                // the far plane, and no look at the depth, in the dark look: the spot on the ground behind the pixel is close enough
                // for a soft shade
                #if UNITY_REVERSED_Z
                    float raw = 0.0;
                #else
                    float raw = 1.0;
                #endif
                UNITY_BRANCH
                if (_LS_FogParams.w < 1.5) raw = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    float depth = raw;
                    bool nothing = raw < 0.00001;
                #else
                    float depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
                    bool nothing = raw > 0.99999;
                #endif
                float3 ws = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                // nothing was drawn here (the far plane): take the spot where the line of sight meets the ground instead,
                // so the clouds do not smear into streaks out there
                if (nothing)
                {
                    float3 ray = ws - _WorldSpaceCameraPos;
                    float t = ray.y < -0.0001 ? saturate((_LS_FogParams.y - _WorldSpaceCameraPos.y) / ray.y) : 1.0;
                    ws = _WorldSpaceCameraPos + ray * t;
                }

                // what the mask says about this spot (outside the map everything is fog)
                float2 muv = (ws.xz - _LS_FogRect.xy) * _LS_FogRect.zw;
                float clear = SampleMask(muv);
                float2 inside = step(0.0, muv) * step(muv, 1.0);
                clear *= inside.x * inside.y;
                float fog = 1.0 - clear;

                // the dark look: no clouds, what nobody of your side sees is only dimmed
                UNITY_BRANCH
                if (_LS_FogParams.w > 1.5)
                    return half4(_Dark.rgb, _Dark.a * smoothstep(0.28, 0.72, fog) * saturate(_LS_FogParams.x));

                // puffs: two layers of soft noise drifting slowly in different directions
                float2 p = (ws.xz - _LS_FogRect.xy) / max(0.5, _PuffSize) * _LS_FogParams.z;
                float n = SAMPLE_TEXTURE2D(_LS_FogNoise, sampler_LS_FogNoise, p + _LS_FogDrift.xy).r * 0.62
                        + SAMPLE_TEXTURE2D(_LS_FogNoise, sampler_LS_FogNoise, p * 2.3 + _LS_FogDrift.zw).g * 0.38;

                // the noise pushes the edge of the bank in and out, which makes the cloud outline
                float edge = fog + (n - 0.5) * _Puff;
                float a = smoothstep(0.46 - _Soft, 0.46 + _Soft, edge);
                float body = smoothstep(0.46 + _Soft, 0.98, edge);
                half3 col = lerp(_Shade.rgb, _Color.rgb, body);

                // a soft shadow on the clear ground just outside the bank
                float rim = smoothstep(0.28 - _Soft, 0.46 - _Soft, edge) * (1.0 - a) * _Shadow.a;
                col = lerp(_Shadow.rgb, col, a);
                float alpha = max(a, rim);
                // the thin look: the same clouds, but the map shows through
                if (_LS_FogParams.w > 0.5) alpha *= _Thin;

                return half4(col, alpha * saturate(_LS_FogParams.x));
            }
            ENDHLSL
        }
    }
}
