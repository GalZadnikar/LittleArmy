// The circle around a downed soldier. A teammate has to stand in it; while he does, the ring fills up clockwise
// from the top (_Fill 0..1, set per soldier through a property block) and the inside turns from the ring color to the fill color.
Shader "LittleSoilders/ReviveRing"
{
    Properties
    {
        _BaseColor ("Ring color", Color) = (1, 0.55, 0.15, 0.9)
        _FillColor ("Fill color", Color) = (0.35, 1, 0.45, 1)
        _Fill ("Fill", Range(0, 1)) = 0
        _Inner ("Inner radius", Range(0, 1)) = 0.86
        _Outer ("Outer radius", Range(0, 1)) = 0.97
        _Inside ("Inside alpha", Range(0, 1)) = 0.1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+11" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ReviveRing"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _FillColor;
                float _Fill;
                float _Inner;
                float _Outer;
                float _Inside;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv * 2.0 - 1.0;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float r = length(i.uv);
                float aa = max(fwidth(r), 0.0005) * 1.5;
                float ring = smoothstep(_Inner - aa, _Inner + aa, r) * (1.0 - smoothstep(_Outer - aa, _Outer + aa, r));
                // 0 at the top of the quad, growing clockwise
                float ang = frac(atan2(i.uv.x, i.uv.y) / 6.28318530718 + 1.0);
                float filled = step(ang, _Fill) * step(0.001, _Fill);
                half4 ringColor = lerp(_BaseColor, _FillColor, filled);
                float inside = (1.0 - smoothstep(_Inner - aa, _Inner + aa, r)) * _Inside;
                half3 insideColor = lerp(_BaseColor.rgb, _FillColor.rgb, saturate(_Fill * 1.2));
                half4 c;
                c.rgb = lerp(insideColor, ringColor.rgb, ring);
                c.a = max(ring * ringColor.a, inside);
                return c;
            }
            ENDHLSL
        }
    }

    FallBack Off
}
