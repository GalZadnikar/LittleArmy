// Clean toon bullet: a solid two-tone shape (bright core, dark rim) worked out from the UVs, so its edges stay sharp at any size.
// It is alpha blended on purpose: glowing (additive) bullets vanish on the light ground of the maps.
// Shape 0 = the bullet: a flat card, uv.y runs from the back (0) to the tip (1). The core is open at the back, so it runs on into the tail.
// Shape 1 = the tail: a trail renderer, uv.x runs from the bullet (0) to the end (1).
// Colours: the game uses the Neutral tonemapper, which needs about 4 to show a full-bright channel, so (4, 1.4, 0.05) is a clean yellow.
Shader "LittleSoilders/Tracer"
{
    Properties
    {
        [HDR] _CoreColor ("Core", Color) = (4, 1.48, 0.06, 1)
        [HDR] _RimColor ("Rim", Color) = (2.6, 0.1, 0.01, 1)
        [Enum(Bullet, 0, Tail, 1)] _Shape ("Shape", Float) = 0
        _Rim ("Rim width (share of the half width)", Range(0, 0.9)) = 0.34
        _Nose ("Bullet: length of the point (share of the length)", Range(0.05, 1)) = 0.6
        _LengthRatio ("Bullet: length / half width", Float) = 5
        _Fade ("Tail: how quickly it fades (higher = shorter)", Range(0.2, 4)) = 1.1
        _TailCore ("Tail: how far the core reaches down the tail", Range(0.05, 1)) = 0.75
        _Hot ("Bullet: white-hot middle", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Tracer"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _RimColor;
                float _Shape;
                float _Rim;
                float _Nose;
                float _LengthRatio;
                float _Fade;
                float _TailCore;
                float _Hot;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            // 0 outside, 1 inside, one pixel of soft edge in between
            float Edge(float d)
            {
                return saturate(d / max(fwidth(d), 1e-5) + 0.5);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float inside, core, hot = 0.0;
                if (_Shape < 0.5)
                {
                    float x = abs(i.uv.x * 2.0 - 1.0);
                    float y = i.uv.y;
                    // straight sides, then an even curve to a slightly blunt point
                    float k = saturate((y - (1.0 - _Nose)) / _Nose);
                    float width = sqrt(saturate(1.0 - k * k));
                    float d = width - x;
                    inside = Edge(d) * Edge(y * _LengthRatio);
                    float depth = min(d, (1.0 - y) * _LengthRatio * 0.6);
                    core = Edge(depth - _Rim);
                    // the middle of the round glows almost white: three clean tones instead of two
                    hot = Edge(depth - _Rim - (1.0 - _Rim) * 0.5) * _Hot;
                }
                else
                {
                    float across = abs(i.uv.y * 2.0 - 1.0);
                    float left = 1.0 - i.uv.x;
                    inside = Edge(1.0 - across) * pow(saturate(left), _Fade);
                    core = Edge((1.0 - _Rim) * saturate(1.0 - i.uv.x / _TailCore) - across);
                }
                half4 c = lerp(_RimColor, _CoreColor, core);
                c.rgb = lerp(c.rgb, lerp(_CoreColor.rgb, half3(4.0, 4.0, 4.0), 0.72), hot);
                c.a *= inside * i.color.a;
                return c;
            }
            ENDHLSL
        }
    }

    FallBack Off
}
