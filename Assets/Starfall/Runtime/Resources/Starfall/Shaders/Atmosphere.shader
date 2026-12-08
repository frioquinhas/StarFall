// Planet atmosphere for HDRP: one shell (R * 1.07) that ray-marches light scattering through the air.
//  - from space: a glowing blue limb, haze over the day side, a warm terminator, dark night side
//  - from inside: the day sky (zenith colour, bright hazy horizon, sun glow, red/orange sunsets)
//  - aerial perspective: distant terrain fades into the air colour (scene depth limits each ray)
// Back faces with ZTest Always, so it covers the screen both outside and inside the shell; the scene depth
// tells each ray where it hits ground. The planet radius is derived from the shell (shell = 1.07 R).
Shader "Starfall/Atmosphere"
{
    Properties
    {
        _Color ("Scattering colour", Color) = (0.45, 0.72, 1, 1)
        _Intensity ("Intensity", Float) = 1.6
        _Power ("Unused", Float) = 2.2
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

    struct Attributes { float3 positionOS : POSITION; };
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionRWS : TEXCOORD0;
        float3 centreRWS : TEXCOORD1;
        float shellR : TEXCOORD2;
    };

    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionRWS = TransformObjectToWorld(v.positionOS);   // camera-relative in HDRP
        o.centreRWS = TransformObjectToWorld(float3(0, 0, 0));
        o.shellR = length(o.positionRWS - o.centreRWS);
        o.positionCS = TransformWorldToHClip(o.positionRWS);
        return o;
    }

    // entry/exit distances of a ray (origin o, unit dir d) through a sphere of radius r at the origin
    float2 RaySphere(float3 o, float3 d, float r)
    {
        float b = dot(o, d), c = dot(o, o) - r * r, h = b * b - c;
        if (h < 0) return float2(1e9, -1e9);
        h = sqrt(h);
        return float2(-b - h, -b + h);
    }

    float4 Frag(Varyings i) : SV_Target
    {
        // work in units of the atmosphere's thickness, so numbers stay small on 50 km worlds
        float Ra = i.shellR, Rp = Ra / 1.15, Hs = Ra - Rp;   // shell = 1.15 R (Universe): room for a wide soft halo
        float ra = Ra / Hs, rp = Rp / Hs;
        float3 o = -i.centreRWS / Hs;                 // camera (origin in RWS) relative to the planet centre
        float3 d = normalize(i.positionRWS);
        float2 ta = RaySphere(o, d, ra);
        if (ta.y <= 0) discard;
        float t0 = max(ta.x, 0), t1 = ta.y;
        float2 tp = RaySphere(o, d, rp * 0.998);
        if (tp.x > 0) t1 = min(t1, tp.x);
        // the scene: terrain, ships, trees end the ray where they are
        float depth = LoadCameraDepth(uint2(i.positionCS.xy));
        #if UNITY_REVERSED_Z
        bool sky = depth <= 0.0000001;
        #else
        bool sky = depth >= 0.9999999;
        #endif
        if (!sky)
        {
            PositionInputs pin = GetPositionInput(i.positionCS.xy, _ScreenSize.zw, depth, UNITY_MATRIX_I_VP, UNITY_MATRIX_V);
            t1 = min(t1, length(pin.positionWS) / Hs);
        }
        if (t1 <= t0) discard;

        float3 sun = normalize(_SunDir.xyz);
        float3 beta = pow(saturate(_Color.rgb / max(max(_Color.r, _Color.g), max(_Color.b, 0.05))), 1.6) + 0.03;   // what the air scatters most (saturated)
        const int N = 16;
        float ds = (t1 - t0) / N;
        float3 odView = 0, sum = 0;
        [loop] for (int k = 0; k < N; k++)
        {
            float t = t0 + (k + 0.5) * ds;
            float3 p = o + d * t;
            float r = length(p);
            float h = saturate(r - rp);                                   // 0 at the ground, 1 at the top of the air
            float rho = exp(-h * 5.0) * (1.0 - smoothstep(0.7, 1.0, h));   // long soft tail: the halo fades far above the ground
            odView += beta * rho * ds;
            float mu = dot(p / r, sun);
            float muH = -sqrt(saturate(1.0 - (rp * rp) / (r * r)));      // below this the planet hides the sun
            float lit = saturate((mu - muH) * 8.0);
            float odSun = 0.45 * exp(-h * 5.0) / (max(mu, 0.0) + 0.08);   // slant path to the sun: long ones turn gold/orange at the terminator
            float3 tsun = exp(-beta * odSun);                             // long paths lose blue: orange sunsets
            sum += rho * tsun * exp(-odView) * lit * ds;
        }
        float cosT = dot(d, sun);
        float rayleigh = 0.75 * (1.0 + cosT * cosT);
        float g = 0.8, mie = 0.05 * (1.0 - g * g) / pow(max(1.0 + g * g - 2.0 * g * cosT, 1e-3), 1.5);
        float3 col = (beta * rayleigh + float3(1.0, 0.9, 0.75) * mie) * sum * (2.2 * _Intensity);
        float3 trans = exp(-odView);
        float alpha = dot(trans, float3(0.3333, 0.3333, 0.3334));
        if (!sky)
        {
            // moderate haze on the ground (the look pass adds its own); from space keep the surface crisp:
            // continents and clouds must read through the air, only a thin blue veil and the bright limb
            float outside = smoothstep(0.3, 1.2, length(o) - rp);
            float k = lerp(0.45, 0.16, outside);
            col *= k; alpha = lerp(1.0, alpha, lerp(0.3, 0.2, outside));   // Gemini (relief1): the near and middle ground were washed out
            col = min(col, float3(0.35, 0.45, 0.6) * (1.0 + 2.0 * (1.0 - outside)));   // grazing paths must not turn the disc white
            // aerial perspective near the ground: distant hills, forest and sea fade into the colour of the horizon sky,
            // which is golden when the sun is low (sunlight reaching the camera after a long slant path loses its blue)
            float3 pc = o + d * t0; float rc = length(pc);
            float hc = saturate(rc - rp), muc = dot(pc / rc, sun);
            float3 tsunC = exp(-beta * (0.45 * exp(-hc * 5.0) / (max(muc, 0.0) + 0.08)));
            float3 horizon = 1.1 * 2.2 * _Intensity * tsunC * (1.0 - exp(-beta)) * saturate(muc * 8.0 + 0.3);
            float fog = (1.0 - exp(-(t1 - t0) * Hs / 22000.0)) * 0.4 * (1.0 - outside);   // clear for a few km, haze on the far hills
            col = col * (1.0 - fog) + horizon * fog; alpha *= 1.0 - fog;
        }
        if (sky)
        {
            // only rays that dip into the low, dense air glow; a camera high in the thin upper shell (ships in orbit)
            // must not see a flat veil over the whole of space
            float tc = clamp(-dot(o, d), t0, t1);
            float hmin = length(o + d * tc) - rp;
            float keep = 1.0 - smoothstep(0.22, 0.55, hmin);
            col *= keep; alpha = lerp(1.0, alpha, keep);
        }
        return float4(col, alpha);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Name "Atmosphere"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One SrcAlpha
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
