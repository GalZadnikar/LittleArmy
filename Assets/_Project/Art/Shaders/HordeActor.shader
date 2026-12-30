Shader "LittleSoilders/HordeActor"
{
    // The characters of the crowd. No bones: _Places holds where every corner of the mesh is at every moment of every move, a column
    // for each corner (uv1.x) and a row for each moment, _Normals which way it looks there. _Move says for every figure which two
    // moments to mix. Light is worked out per vertex, like in HordeCrowd.
    // The vertex colour says what may be painted: red = first colour, blue = second colour, green = skin.
    Properties
    {
        [NoScaleOffset] _BaseMap ("Picture", 2D) = "white" {}
        [NoScaleOffset] _Places ("Places", 2D) = "black" {}
        [NoScaleOffset] _Normals ("Normals", 2D) = "black" {}
        _First ("First colour, alpha = how much of it", Color) = (1,1,1,0)
        _Second ("Second colour, alpha = how much of it", Color) = (1,1,1,0)
        _Skin ("Skin, multiplied", Vector) = (1,1,1,1)
        _Glow ("Own light", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _First;
            half4 _Second;
            half4 _Skin;
            half _Glow;
        CBUFFER_END
        UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_DEFINE_INSTANCED_PROP(float4, _Move) // x and y = the rows of the two moments, z = how much of the second one
        UNITY_INSTANCING_BUFFER_END(Props)
        TEXTURE2D(_Places);  SAMPLER(sampler_Places);
        TEXTURE2D(_Normals); SAMPLER(sampler_Normals);

        // the pictures are smooth from row to row, so everything between two moments comes for free
        float3 PlaceOf(float column)
        {
            float4 m = UNITY_ACCESS_INSTANCED_PROP(Props, _Move);
            return lerp(SAMPLE_TEXTURE2D_LOD(_Places, sampler_Places, float2(column, m.x), 0).xyz, SAMPLE_TEXTURE2D_LOD(_Places, sampler_Places, float2(column, m.y), 0).xyz, m.z);
        }

        half3 NormalOf(float column)
        {
            float4 m = UNITY_ACCESS_INSTANCED_PROP(Props, _Move);
            half3 n = SAMPLE_TEXTURE2D_LOD(_Normals, sampler_Normals, float2(column, m.z > 0.5 ? m.y : m.x), 0).xyz * 2.0 - 1.0;
            return normalize(mul((float3x3)GetObjectToWorldMatrix(), n));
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
            #pragma instancing_options assumeuniformscaling
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            half4 _HordeAmbient;   // set by HordeManager
            float4 _HordeGlow;     // xyz = the leader, w = strength

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float2 column : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 uv : TEXCOORD0; half3 keep : TEXCOORD1; half4 paint : TEXCOORD2; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 ws = TransformObjectToWorld(PlaceOf(v.column.x));
                half3 n = NormalOf(v.column.x);
                half3 light = _MainLightColor.rgb * saturate(dot(n, _MainLightPosition.xyz)) + _HordeAmbient.rgb;
                float3 d = _HordeGlow.xyz - ws;
                half near = saturate(1.0 - dot(d, d) / 30.0);
                light += half3(0.25, 1.0, 0.4) * (near * near * _HordeGlow.w);
                light = lerp(light, half3(1.15, 1.15, 1.15), _Glow);

                half first = v.color.r * _First.a, second = v.color.b * _Second.a;
                o.uv = float3(v.uv, v.column.y);
                o.keep = lerp(half3(1, 1, 1), _Skin.rgb, v.color.g) * light;
                o.paint = half4((_First.rgb * first + _Second.rgb * second) / max(first + second, 0.001) * light, first + second);
                o.positionCS = TransformWorldToHClip(ws);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy).rgb;
                half shade = dot(t, half3(0.3, 0.4, 0.3)) * i.uv.z; // folds and edges of the picture stay in a painted part
                return half4(lerp(t * i.keep, i.paint.rgb * shade, i.paint.a), 1);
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
            struct Attributes { float4 positionOS : POSITION; float2 column : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 ws = TransformObjectToWorld(PlaceOf(v.column.x));
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, NormalOf(v.column.x), _LightDirection));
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
            #pragma instancing_options assumeuniformscaling
            struct Attributes { float4 positionOS : POSITION; float2 column : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                return TransformObjectToHClip(PlaceOf(v.column.x));
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
