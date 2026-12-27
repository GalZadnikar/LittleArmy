// Water / lava sheet that shows through wherever the ground was dug below it.
// One shader, two looks: _Lava = 0 is see-through rippling water, _Lava = 1 is glowing lava with a drifting crust.
Shader "LittleSoilders/Liquid"
{
    Properties
    {
        _Lava ("Lava (0 = water, 1 = lava)", Range(0, 1)) = 0
        [Header(Water)]
        _WaterColor ("Water Color", Color) = (0.16, 0.55, 0.92, 0.82)
        _WaterLight ("Water Ripple Color", Color) = (0.62, 0.9, 1.0, 0.95)
        [Header(Lava)]
        _LavaColor ("Lava Color", Color) = (1.0, 0.42, 0.06, 1)
        _LavaHot ("Lava Hot Color", Color) = (1.0, 0.92, 0.35, 1)
        _LavaCrust ("Lava Crust Color", Color) = (0.22, 0.07, 0.04, 1)
        _LavaGlow ("Lava Brightness", Float) = 1.8
        _Scale ("Pattern Scale", Float) = 1.4
        _Speed ("Flow Speed", Float) = 0.7
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-20" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Liquid"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _WaterColor;
                half4 _WaterLight;
                half4 _LavaColor;
                half4 _LavaHot;
                half4 _LavaCrust;
                half _Lava;
                half _LavaGlow;
                float _Scale;
                float _Speed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            // cheap flowing pattern, 0..1
            half Flow(float2 p, float t)
            {
                half n = sin(p.x * 1.3 + t) * sin(p.y * 1.7 - t * 0.8);
                n += sin((p.x + p.y) * 0.9 + t * 1.3) * 0.5;
                n += sin((p.x - p.y) * 2.3 - t * 0.6) * 0.25;
                return n / 1.75 * 0.5 + 0.5;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.positionWS.xz * _Scale;
                float t = _Time.y * _Speed;
                half a = Flow(p, t);
                half b = Flow(p * 2.1 + 7.3, -t * 1.4);

                // water: thin bright ripple lines
                half ripple = smoothstep(0.47, 0.5, a) * (1.0 - smoothstep(0.5, 0.53, a));
                ripple = max(ripple, 0.6 * smoothstep(0.62, 0.66, b) * (1.0 - smoothstep(0.66, 0.7, b)));
                half4 water = lerp(_WaterColor, _WaterLight, ripple);

                // lava: dark crust plates with hot cracks between them
                half heat = smoothstep(0.25, 0.75, a * 0.65 + b * 0.35);
                half3 lava = lerp(_LavaCrust.rgb, _LavaColor.rgb, smoothstep(0.2, 0.55, heat));
                lava = lerp(lava, _LavaHot.rgb, smoothstep(0.7, 0.95, heat));
                lava *= lerp(1.0, _LavaGlow, smoothstep(0.3, 0.8, heat));

                half4 c = lerp(water, half4(lava, 1.0), _Lava);
                return c;
            }
            ENDHLSL
        }
    }

    FallBack Off
}
