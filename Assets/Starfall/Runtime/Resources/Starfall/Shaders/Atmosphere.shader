// Rim-lit atmosphere shell for HDRP: brightest at the limb, lit on the sun side, additive.
Shader "Starfall/Atmosphere"
{
    Properties
    {
        _Color ("Color", Color) = (0.45, 0.72, 1, 1)
        _Intensity ("Intensity", Float) = 1.6
        _Power ("Rim power", Float) = 2.2
        _SunDir ("Direction to sun (world)", Vector) = (1, 0, 0, 0)
    }
    HLSLINCLUDE
    #pragma target 4.5
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

    CBUFFER_START(UnityPerMaterial)
    float4 _Color;
    float _Intensity;
    float _Power;
    float4 _SunDir;
    CBUFFER_END

    struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionRWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };

    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionRWS = TransformObjectToWorld(v.positionOS);   // camera-relative in HDRP
        o.positionCS = TransformWorldToHClip(o.positionRWS);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        return o;
    }

    float4 Frag(Varyings i) : SV_Target
    {
        float3 n = normalize(i.normalWS);
        float3 viewDir = normalize(-i.positionRWS);
        float rim = pow(saturate(1.0 - abs(dot(n, viewDir))), _Power);
        float lit = smoothstep(-0.35, 0.6, dot(n, normalize(_SunDir.xyz)));
        float3 col = _Color.rgb * rim * (lit * 1.6 + 0.03) * _Intensity;
        return float4(col, 1);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Name "Atmosphere"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
