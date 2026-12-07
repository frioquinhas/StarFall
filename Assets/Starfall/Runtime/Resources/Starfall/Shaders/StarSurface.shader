// The face of a star: boiling granulation, slow dark spots, limb darkening and a hot rim.
Shader "Starfall/StarSurface"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.9, 0.7, 1)
        _Intensity ("Intensity", Float) = 6
        _Scale ("Granulation scale", Float) = 38
    }
    HLSLINCLUDE
    #pragma target 4.5
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

    CBUFFER_START(UnityPerMaterial)
    float4 _Color;
    float _Intensity;
    float _Scale;
    CBUFFER_END

    struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionRWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 dirOS : TEXCOORD2; };

    float Hash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
    float VNoise(float3 x)
    {
        float3 i = floor(x); float3 f = frac(x); f = f * f * (3.0 - 2.0 * f);
        return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                    lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
    }
    float Fbm(float3 p) { float a = 0, w = 0.5; for (int i = 0; i < 5; i++) { a += w * VNoise(p); p = p * 2.03 + 17.1; w *= 0.5; } return a; }

    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionRWS = TransformObjectToWorld(v.positionOS);
        o.positionCS = TransformWorldToHClip(o.positionRWS);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.dirOS = normalize(v.positionOS);
        return o;
    }

    float4 Frag(Varyings i) : SV_Target
    {
        float3 n = normalize(i.normalWS);
        float3 viewDir = normalize(GetPrimaryCameraPosition() - i.positionRWS);
        float mu = saturate(dot(n, viewDir));
        float t = _Time.y;
        float3 p = i.dirOS * _Scale;
        // granulation: two layers drifting against each other
        float g = Fbm(p + float3(t * 0.05, 0, t * 0.03)) * 0.6 + Fbm(p * 2.3 - float3(0, t * 0.08, 0)) * 0.4;
        g = smoothstep(0.3, 0.75, g);
        // spots: rare, large, slow
        float s = Fbm(i.dirOS * 3.0 + t * 0.004);
        float spot = smoothstep(0.66, 0.74, s);
        float limb = 0.35 + 0.65 * pow(mu, 0.45);
        float3 hot = lerp(_Color.rgb, float3(1, 1, 1), 0.55);
        float3 col = lerp(_Color.rgb * 0.45, hot, g) * limb;
        col *= 1.0 - spot * 0.7;
        col += _Color.rgb * pow(1.0 - mu, 4.0) * 0.35;     // glowing rim
        return float4(col * _Intensity, 1);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Name "StarSurface"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
