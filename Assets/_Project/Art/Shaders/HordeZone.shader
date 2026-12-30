Shader "LittleSoilders/HordeZone"
{
    // Flat warnings on the ground: how far the guns reach, the lane of a charging car, the place a rocket will hit.
    // The mesh is a unit disc, ring or square. Of its matrix, x and z are the size in metres and y is the strength (0..1).
    // Many ranges together get one common outline: the insides are drawn first and marked in the stencil, the lines only outside them.
    Properties
    {
        _Color ("Colour", Color) = (1,0.2,0.1,0.3)
        _Width ("Width of the line in metres (rings only)", Float) = 0
        _Dash ("Length of a dash in metres, 0 = unbroken (rings only)", Float) = 0
        _Speed ("How fast the dashes go round", Float) = 0
        _Ref ("Stencil value", Float) = 0
        _Mask ("Stencil bits", Float) = 255
        _Comp ("Stencil comparison", Float) = 8
        _Op ("Stencil operation", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            Name "Zone"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1
            Stencil { Ref [_Ref] ReadMask [_Mask] WriteMask [_Mask] Comp [_Comp] Pass [_Op] }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Width;
                float _Dash;
                float _Speed;
                float _Ref;
                float _Mask;
                float _Comp;
                float _Op;
            CBUFFER_END

            // uv.x = round the ring 0..1, uv.y = 0 on the inner edge, 1 on the outer edge
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 dash : TEXCOORD0; half strength : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float4x4 m = GetObjectToWorldMatrix();
                float size = length(float3(m._m00, m._m10, m._m20));
                float3 p = float3(v.positionOS.x, 0, v.positionOS.z);
                if (_Width > 0) p *= 1.0 - _Width * (1.0 - v.uv.y) / max(size, 0.01);
                float around = 6.2831853 * size;
                o.dash = float2(_Dash > 0 ? v.uv.x * max(round(around / (_Dash * 1.7)), 3.0) + _Time.y * _Speed : 0, 0);
                o.strength = saturate(length(float3(m._m01, m._m11, m._m21)));
                o.positionCS = TransformWorldToHClip(TransformObjectToWorld(p));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (_Dash > 0) clip(0.6 - frac(i.dash.x));
                return half4(_Color.rgb, _Color.a * i.strength);
            }
            ENDHLSL
        }
    }
}
