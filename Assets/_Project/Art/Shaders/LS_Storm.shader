// The edge of the storm in battle royale (StormWall.cs). uv.y 0..1 = the curtain from foot to top, 2..3 = the veil on the ground outside.
// uv.x = meters along the edge.
Shader "LittleSoilders/Storm"
{
    Properties
    {
        [HDR] _Edge ("Edge", Color) = (2.6, 1.1, 4, 1)
        _Veil ("Veil", Color) = (0.42, 0.16, 0.8, 0.42)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+30" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Edge;
                half4 _Veil;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float2 ground : TEXCOORD1; };

            Varyings vert (Attributes v)
            {
                Varyings o;
                float3 w = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(w);
                o.uv = v.uv;
                o.ground = w.xz;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float t = _Time.y;
                if (i.uv.y > 1.5)
                {
                    // slow bands drift over the ground outside
                    half band = 0.5 + 0.5 * sin(i.ground.x * 0.7 + i.ground.y * 0.9 + t * 1.6 + 1.5 * sin(i.ground.x * 0.31 - t * 0.7));
                    return half4(_Veil.rgb * (0.8 + 0.35 * band), _Veil.a * (0.75 + 0.35 * band));
                }
                half up = saturate(i.uv.y);
                // tongues of light that run up the curtain
                half a = 0.5 + 0.5 * sin(i.uv.x * 1.7 + t * 1.3 + 2.0 * sin(up * 5.0 - t * 2.2));
                half b = 0.5 + 0.5 * sin(i.uv.x * 3.9 - t * 2.1 + up * 7.0);
                half fade = (1.0 - up) * (1.0 - up);
                half foot = smoothstep(0.34, 0.24, up);
                half alpha = saturate(fade * (0.35 + 0.45 * a * b) + foot * 0.35);
                return half4(_Edge.rgb * (0.55 + 0.6 * a * b + foot * 0.4), alpha);
            }
            ENDHLSL
        }
    }
}
