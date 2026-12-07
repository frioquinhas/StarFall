// Daytime sky seen from inside a planet's atmosphere (HDRP): a camera-centred inverted sphere, alpha-blended over
// the space backdrop. Blue-ish (planet tint) at the zenith, pale and warm at the horizon, a soft glow around the
// sun, fading out with altitude and at night. Terrain nearer than the dome hides it; farther terrain gets hazed.
Shader "Starfall/SkyDome"
{
    Properties
    {
        _Color ("Atmosphere colour", Color) = (0.45, 0.72, 1, 1)
        _Up ("Local up (world)", Vector) = (0, 1, 0, 0)
        _SunDir ("Direction to sun (world)", Vector) = (1, 0, 0, 0)
        _Day ("Daylight 0..1", Float) = 1
        _Density ("Density 0..1", Float) = 1
        _Bright ("Brightness", Float) = 1
    }
    HLSLINCLUDE
    #pragma target 4.5
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

    CBUFFER_START(UnityPerMaterial)
    float4 _Color;
    float4 _Up;
    float4 _SunDir;
    float _Day;
    float _Density;
    float _Bright;
    CBUFFER_END

    struct Attributes { float3 positionOS : POSITION; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionRWS : TEXCOORD0; };

    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionRWS = TransformObjectToWorld(v.positionOS);
        o.positionCS = TransformWorldToHClip(o.positionRWS);
        return o;
    }

    float4 Frag(Varyings i) : SV_Target
    {
        float3 v = normalize(i.positionRWS);
        float3 up = normalize(_Up.xyz), sun = normalize(_SunDir.xyz);
        float h = dot(v, up);
        float zen = saturate(h);
        float3 horizonCol = lerp(_Color.rgb, float3(1.0, 0.86, 0.7), 0.55);
        float3 zenithCol = lerp(_Color.rgb, _Color.rgb * _Color.rgb * 1.5, 0.45);   // deeper, more saturated overhead
        float3 col = lerp(horizonCol, zenithCol, pow(zen, 0.45));
        float s = saturate(dot(v, sun));
        col += float3(1.0, 0.8, 0.55) * (pow(s, 8.0) * 0.35 + pow(s, 64.0) * 0.8);
        // warm band at the horizon when the sun is low
        float low = 1.0 - saturate(abs(dot(up, sun)) * 3.0);
        col = lerp(col, float3(1.0, 0.55, 0.35), low * exp(-abs(h) * 8.0) * 0.6);
        float a = _Density * _Day * lerp(0.82, 0.97, smoothstep(0.0, 0.6, h));   // continuous across the horizon (no seam)
        return float4(col * _Bright * (0.35 + 0.65 * _Day), a);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Name "SkyDome"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Front
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
