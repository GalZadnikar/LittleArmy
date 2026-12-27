// Shared by LittleSoilders/Soldier and LittleSoilders/SoldierGhost: the vertex stage and the color of a soldier.
#ifndef LS_SOLDIER_LIT_INCLUDED
#define LS_SOLDIER_LIT_INCLUDED

TEXTURE2D(_BaseMap);
SAMPLER(sampler_BaseMap);

// muzzle flashes and explosions light the fighters next to them (set by GameFeel)
float4 _LS_FlashPos;
float4 _LS_FlashColor;

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    half3 normalWS : TEXCOORD1;
    float2 uv : TEXCOORD2;
};

Varyings vert(Attributes v)
{
    Varyings o;
    float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
    o.positionWS = positionWS;
    o.positionCS = TransformWorldToHClip(positionWS);
    o.normalWS = TransformObjectToWorldNormal(v.normalOS);
    o.uv = v.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
    return o;
}

half3 SoldierColor(Varyings i)
{
    half3 n = normalize(i.normalWS);
    half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;

    // a little of the team color in the cloth itself: its hue, at the brightness the cloth had
    half3 team = _TeamColor.rgb / max(max(_TeamColor.r, max(_TeamColor.g, _TeamColor.b)), 0.001);
    half lum = dot(albedo, half3(0.3, 0.59, 0.11));
    albedo = lerp(albedo, team * (lum * 1.5 + 0.06), _TeamTint);

    #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
        float4 shadowCoord = ComputeScreenPos(TransformWorldToHClip(i.positionWS));
    #else
        float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
    #endif
    Light mainLight = GetMainLight(shadowCoord);
    // wrapped a little, so the shaded side of a small round soldier does not go black
    half ndl = saturate(dot(n, mainLight.direction) * 0.8 + 0.2);
    half lit = ndl * mainLight.shadowAttenuation;
    half3 ambient = SampleSH(n);
    half3 lighting = mainLight.color * lit + ambient * lerp(_ShadowTint.rgb, half3(1, 1, 1), lit);

    float3 toFlash = _LS_FlashPos.xyz - i.positionWS;
    half flashAtt = saturate(1.0 - length(toFlash) / max(_LS_FlashPos.w, 0.01));
    lighting += _LS_FlashColor.rgb * flashAtt * flashAtt;

    half3 color = albedo * lighting;

    // the glow around the outline: strongest where the surface turns away from the camera
    half3 view = normalize(GetWorldSpaceViewDir(i.positionWS));
    half rim = pow(1.0 - saturate(dot(n, view)), _RimPower) * _RimStrength;
    color = lerp(color, _TeamColor.rgb, saturate(rim));
    return color;
}

#endif
