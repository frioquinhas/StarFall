// Sea of clouds for HDRP: a low cloud layer between two spheres (base and top radius) that fills the valleys of some
// worlds, with mountain tops and spires standing out of it (concept frame h1). Ray-marched per pixel from a small
// back-faced sphere around the camera (ZTest Always), limited by the scene depth so peaks cut through it.
// Noise lives in planet space (_Rot turns world directions into planet-local ones), so the clouds stay put as the
// planet spins and drift slowly with _Drift.
Shader "Starfall/CloudSea"
{
    Properties
    {
        _SunDir ("Direction to sun (world)", Vector) = (1, 0, 0, 0)
        _SunCol ("Sun colour", Color) = (4, 3.6, 3, 1)
        _Sky ("Ambient sky colour", Color) = (.5, .6, .8, 1)
        _Centre ("Planet centre (camera relative)", Vector) = (0, -100000, 0, 0)
        _Radii ("Base radius, top radius, fade start, fade end", Vector) = (100000, 100500, 20000, 45000)
        _Fade ("Visibility", Float) = 1
    }
    HLSLINCLUDE
    #pragma target 4.5
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

    CBUFFER_START(UnityPerMaterial)
    float4 _SunDir;
    float4 _SunCol;
    float4 _Sky;
    float4 _Centre;
    float4 _Radii;
    float _Fade;
    float4x4 _Rot;
    float4 _Drift;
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

    float Hash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
    float VNoise(float3 x)
    {
        float3 i = floor(x), f = frac(x); f = f * f * (3.0 - 2.0 * f);
        return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                    lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
    }
    float Fbm(float3 p, int oct)
    {
        float s = 0, a = 0.5;
        for (int k = 0; k < oct; k++) { s += a * VNoise(p); p = p * 2.03 + 17.1; a *= 0.5; }
        return s;
    }

    // ray vs sphere at the origin: entry/exit distances (no hit = empty interval); written to keep precision when
    // |o| and r are both ~100 km and nearly equal
    float2 RaySphere(float3 o, float3 d, float r)
    {
        float lo = length(o);
        float b = dot(o, d), c = (lo - r) * (lo + r), h = b * b - c;
        if (h < 0) return float2(1e9, -1e9);
        h = sqrt(h);
        return float2(-b - h, -b + h);
    }

    // cloud density at a planet-centred position p (metres); h01 = height in the layer
    float Density(float3 p, float h01, int oct)
    {
        float3 q = mul((float3x3)_Rot, p) + _Drift.xyz;
        float big = Fbm(q / 2600.0, 3);
        float n = big * 0.7 + Fbm(q / 520.0, oct) * 0.3;
        // billowing tops: the layer is full near its base and only the thick parts of the noise reach the top
        return saturate((n - 0.28 - h01 * 0.42) * 4.0) * saturate(h01 * 6.0);
    }

    float4 Frag(Varyings i) : SV_Target
    {
        float Rb = _Radii.x, Rt = _Radii.y;
        float3 o = -_Centre.xyz;                       // camera relative to the planet centre
        float3 d = normalize(i.positionRWS);
        float2 tt = RaySphere(o, d, Rt);
        if (tt.y <= 0) discard;
        float t0 = max(tt.x, 0), t1 = tt.y;
        float2 tb = RaySphere(o, d, Rb);
        float lo = length(o);
        if (lo > Rb) { if (tb.x > 0) t1 = min(t1, tb.x); }   // above the base: stop where the ray goes under it
        else t0 = max(t0, tb.y);                              // below the base (in a valley): start where it comes out
        float depth = LoadCameraDepth(uint2(i.positionCS.xy));
        #if UNITY_REVERSED_Z
        bool sky = depth <= 0.0000001;
        #else
        bool sky = depth >= 0.9999999;
        #endif
        if (!sky)
        {
            PositionInputs pin = GetPositionInput(i.positionCS.xy, _ScreenSize.zw, depth, UNITY_MATRIX_I_VP, UNITY_MATRIX_V);
            t1 = min(t1, length(pin.positionWS));
        }
        float tEnd = min(t1, t0 + 60000.0);
        if (tEnd <= t0) discard;

        float3 sun = normalize(_SunDir.xyz);
        float cosT = dot(d, sun);
        float g = 0.55, phase = 0.6 + 0.9 * (1.0 - g * g) / pow(max(1.0 + g * g - 2.0 * g * cosT, 1e-3), 1.5) * 0.08;
        const int N = 28;
        float jitter = frac(sin(dot(i.positionCS.xy, float2(12.9898, 78.233))) * 43758.5453);
        float trans = 1, tPrev = t0;
        float3 col = 0;
        [loop] for (int k = 0; k < N; k++)
        {
            float u = (k + jitter) / N;
            float t = t0 + (tEnd - t0) * u * u;                // dense steps near the camera, long ones toward the horizon
            float ds = t - tPrev; tPrev = t;
            float3 p = o + d * t;
            float r = length(p);
            float h01 = saturate((r - Rb) / (Rt - Rb));
            float dens = Density(p, h01, t < 8000.0 ? 3 : 1);
            if (dens > 0.001)
            {
                float3 up = p / r;
                float dl = Density(p + sun * 160.0, saturate(h01 + dot(up, sun) * 160.0 / (Rt - Rb)), 1);
                float sunUp = saturate(dot(up, sun) * 6.0 + 0.15);   // the planet shades the layer at night
                float lit = exp(-dl * 2.4) * sunUp;
                float3 c = _SunCol.rgb * lit * phase * (0.55 + 0.45 * h01) + _Sky.rgb * (0.35 + 0.5 * h01);
                float a = 1.0 - exp(-dens * ds / 45.0);
                col += trans * a * c;
                trans *= 1.0 - a;
                if (trans < 0.02) break;
            }
        }
        // the layer thins out with distance from the camera's ground position (beyond the planet texture takes over)
        float camAlt = lo - Rt;
        float vis = _Fade * (1.0 - smoothstep(_Radii.z, _Radii.w, camAlt));
        float alpha = (1.0 - trans) * vis;
        return float4(col * vis, alpha);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Name "CloudSea"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
