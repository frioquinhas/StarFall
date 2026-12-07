// Camera-facing sprites for space effects: stars, nebula puffs, stardust, speed streaks, jump flashes.
// Each sprite is one quad whose four vertices share the sprite centre; the vertex shader spreads them out,
// so thousands of billboards cost one draw call and no CPU work per frame.
//   POSITION   sprite centre (object space)
//   COLOR      tint (rgb) and opacity (a)
//   TEXCOORD0  xy = texture uv, z = rotation (radians), w = twinkle phase (0 = steady)
//   TEXCOORD1  xy = corner (-1..1), z = half size (m), w = streak factor (0 = round sprite)
// _Stretch.xyz is the world streak direction and _Stretch.w the streak length (m) for streak sprites.
// _Fade: x,y = near fade as multiples of the sprite size, z,w = far fade distance (m); w <= 0 disables it.
Shader "Starfall/SpaceSprite"
{
    Properties
    {
        _MainTex ("Texture (premultiplied)", 2D) = "white" {}
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Float) = 1
        _Fade ("Near fade (size x), far fade (m)", Vector) = (0, 0, 0, 0)
        _Stretch ("Streak direction and length", Vector) = (0, 0, 1, 0)
        _Absorb ("Background absorption 0..1", Float) = 0
    }
    HLSLINCLUDE
    #pragma target 4.5
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

    TEXTURE2D(_MainTex);
    SAMPLER(sampler_MainTex);

    CBUFFER_START(UnityPerMaterial)
    float4 _MainTex_ST;
    float4 _Tint;
    float _Intensity;
    float4 _Fade;
    float4 _Stretch;
    float _Absorb;
    CBUFFER_END

    struct Attributes { float3 positionOS : POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; float4 corner : TEXCOORD1; };
    struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };

    Varyings Vert(Attributes v)
    {
        Varyings o;
        float3 center = TransformObjectToWorld(v.positionOS);           // camera-relative in HDRP
        float3 toCam = GetPrimaryCameraPosition() - center;
        float dist = max(length(toCam), 1e-3);
        float3 viewDir = toCam / dist;
        float size = v.corner.z;
        float3 camRight = UNITY_MATRIX_V[0].xyz;
        float3 camUp = UNITY_MATRIX_V[1].xyz;

        float3 pos;
        float streak = _Stretch.w * v.corner.w;
        if (streak > 1e-3)
        {
            float3 axis = normalize(_Stretch.xyz);
            float3 side = cross(axis, viewDir);
            float sl = length(side);
            side = sl > 1e-4 ? side / sl : camRight;
            pos = center + side * (v.corner.x * size) + axis * (v.corner.y * (size + streak));
        }
        else
        {
            float s, c; sincos(v.uv.z, s, c);
            float2 k = float2(c * v.corner.x - s * v.corner.y, s * v.corner.x + c * v.corner.y);
            pos = center + (camRight * k.x + camUp * k.y) * size;
        }
        o.positionCS = TransformWorldToHClip(pos);

        float fade = 1;
        if (_Fade.y > _Fade.x) fade *= saturate((dist / max(size, 1e-3) - _Fade.x) / (_Fade.y - _Fade.x));
        if (_Fade.w > 0) fade *= saturate((_Fade.w - dist) / max(_Fade.w - _Fade.z, 1e-3));
        float tw = 1;
        if (v.uv.w > 0) tw = 0.6 + 0.4 * sin(_Time.y * (1.3 + v.uv.w * 2.7) + v.uv.w * 40.0) * sin(_Time.y * (2.1 + v.uv.w * 1.3) + v.uv.w * 17.0);
        o.color = float4(v.color.rgb * _Tint.rgb * (_Intensity * tw), v.color.a * _Tint.a) * fade;
        o.uv = v.uv.xy;
        return o;
    }

    float4 Frag(Varyings i) : SV_Target
    {
        float4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
        // premultiplied: rgb adds light, alpha (scaled by _Absorb) dims what is behind
        return float4(t.rgb * i.color.rgb * i.color.a, t.a * i.color.a * _Absorb);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Name "SpaceSprite"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
