// A soldier you can see through: what a friend (or you yourself) wears while hidden in tall grass.
// Two passes: the first only writes depth, so the second, which blends, draws the front of the model and nothing behind it.
// Without that, arms, backpack and the inside of the helmet would shine through each other.
Shader "LittleSoilders/SoldierGhost"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        [HDR] _TeamColor ("Team Color (outline glow)", Color) = (0.15, 0.8, 2.2, 1)
        _TeamTint ("Team Tint", Range(0, 1)) = 0.1
        _RimPower ("Outline Sharpness", Range(0.5, 8)) = 4.5
        _RimStrength ("Outline Strength", Range(0, 2)) = 0.8
        _ShadowTint ("Shadow Tint", Color) = (0.62, 0.66, 0.8, 1)
        _Alpha ("Alpha", Range(0, 1)) = 0.55
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _TeamColor;
            half4 _ShadowTint;
            half _TeamTint;
            half _RimPower;
            half _RimStrength;
            half _Alpha;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "DepthFirst"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 vert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 frag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Ghost"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "LS_SoldierLit.hlsl"

            half4 frag(Varyings i) : SV_Target
            {
                half3 color = SoldierColor(i);
                // the outline stays strong while the body fades, so the shape still reads
                half3 view = normalize(GetWorldSpaceViewDir(i.positionWS));
                half rim = pow(1.0 - saturate(dot(normalize(i.normalWS), view)), _RimPower);
                return half4(color, saturate(_Alpha + rim * 0.5));
            }
            ENDHLSL
        }
    }

    FallBack Off
}
