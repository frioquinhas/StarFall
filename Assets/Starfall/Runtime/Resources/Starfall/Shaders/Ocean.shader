// Ocean surface for HDRP planets: a curved patch that follows the camera (Starfall.Explore.Ocean), with waves
// fixed to the planet (no swimming when the patch moves). Rolling swell in the vertices, fine ripples per pixel,
// Fresnel sky reflection, sun glint, deep/shallow body colour with light through the crests, and foam on crests.
// Lit by hand from the sun direction and colour that the component passes each frame.
Shader "Starfall/Ocean"
{
    Properties
    {
        _Deep ("Deep colour", Color) = (0.02, 0.09, 0.16, 1)
        _Shallow ("Crest colour", Color) = (0.05, 0.35, 0.38, 1)
        _Sky ("Sky reflection", Color) = (0.5, 0.7, 1, 1)
        _SunDir ("Direction to sun (world)", Vector) = (0, 1, 0, 0)
        _SunCol ("Sun colour x intensity", Color) = (4, 3.8, 3.5, 1)
        _Fade ("Patch radius (m)", Float) = 8000
        _Rough ("Sea state 0..1", Float) = 0.5
    }
    HLSLINCLUDE
    #pragma target 4.5
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

    CBUFFER_START(UnityPerMaterial)
    float4 _Deep, _Shallow, _Sky, _SunDir, _SunCol;
    float _Fade, _Rough;
    float4x4 _PlanetW2L, _PlanetL2W;   // W2L maps world to planet-local MINUS _Ref (small numbers on 200 km worlds)
    float4 _Ref;                         // planet-local reference point near the camera
    CBUFFER_END
    float _Ph0[8];                       // each wave's phase at _Ref, computed in double precision on the CPU

    struct Attributes { float3 positionOS : POSITION; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionRWS : TEXCOORD0; float3 planetPos : TEXCOORD1; float patchR : TEXCOORD2; float crest : TEXCOORD3; };

    // a fixed set of plane waves in planet space: direction, wavelength (m), amplitude (m)
    #define SF_WAVES 8
    static const float3 WD[8] = {
        float3(0.80, 0.10, 0.59), float3(-0.30, 0.62, 0.72), float3(0.55, -0.70, 0.45), float3(-0.85, -0.20, 0.48),
        float3(0.12, 0.95, -0.28), float3(0.66, 0.44, -0.61), float3(-0.52, 0.31, -0.80), float3(0.27, -0.42, -0.87) };
    static const float WL[8] = { 61, 37, 23, 14.5, 9.1, 5.7, 3.3, 2.1 };
    static const float WA[8] = { 0.55, 0.32, 0.2, 0.12, 0.07, 0.04, 0.022, 0.013 };

    // height and planet-space gradient of the waves at p; 'from' skips the big waves (pixel ripples only)
    float Waves(float3 p, float t, int from, int to, float fade, out float3 grad)
    {
        float h = 0; grad = 0;
        [unroll] for (int k = 0; k < SF_WAVES; k++)
        {
            if (k < from || k >= to) continue;
            float kk = 6.2831853 / WL[k];
            float w = sqrt(9.81 * kk);
            float a = WA[k] * (0.4 + _Rough * 1.2) * fade;
            float ph = dot(p, WD[k]) * kk + _Ph0[k] + t * w + k * 1.7;
            float s = sin(ph);
            float crest = s * 0.5 + 0.5;
            h += a * (crest * crest * 2.0 - 1.0) * 0.8;                    // sharper crests, flatter troughs
            grad += WD[k] * a * kk * 2.0 * crest * cos(ph) * 0.8;
        }
        return h;
    }

    Varyings Vert(Attributes v)
    {
        Varyings o;
        float3 rws = TransformObjectToWorld(v.positionOS);
        float3 absWS = GetAbsolutePositionWS(rws);
        float3 pl = mul(_PlanetW2L, float4(absWS, 1)).xyz;     // relative to _Ref
        float3 upL = normalize(pl + _Ref.xyz);
        float dist = length(rws);
        float3 g;
        float h = Waves(pl, _Time.y, 0, 5, saturate(1.0 - dist / 3000.0), g);
        float3 upW = normalize(mul((float3x3)_PlanetL2W, upL));
        // no vertical displacement: low beaches sit within centimetres of sea level and would flood; the waves live in the normals
        o.positionRWS = rws;
        o.planetPos = pl;
        o.patchR = length(v.positionOS.xz);
        o.crest = h;
        o.positionCS = TransformWorldToHClip(rws);
        return o;
    }

    float4 Frag(Varyings i) : SV_Target
    {
        float dist = length(i.positionRWS);
        float3 upL = normalize(i.planetPos + _Ref.xyz);
        float3 g;
        Waves(i.planetPos, _Time.y, 0, SF_WAVES, saturate(1.0 - dist / 1500.0) * 1.8, g);
        float3 gT = g - upL * dot(g, upL);
        float3 nL = normalize(upL - gT);
        float3 n = normalize(mul((float3x3)_PlanetL2W, nL));
        float3 up = normalize(mul((float3x3)_PlanetL2W, upL));
        float3 v = normalize(-i.positionRWS);
        float3 sun = normalize(_SunDir.xyz);
        float day = saturate(dot(up, sun) * 4.0 + 0.15);

        float ndv = saturate(dot(n, v));
        float fres = 0.1 + 0.9 * pow(1.0 - ndv, 4.0);                           // a touch more reflective than real water: painterly
        float3 r = reflect(-v, n);
        float rUp = saturate(dot(r, up));
        float3 horizon = lerp(_Sky.rgb, float3(0.9, 0.95, 1.0), 0.3) * 1.3;
        float3 sky = lerp(horizon, _Sky.rgb * 0.75, pow(rUp, 0.6));            // pale bright horizon, deeper blue overhead

        // water depth from the scene behind (the sea floor sits just under the surface; it rises at the shore)
        float depth = LoadCameraDepth(uint2(i.positionCS.xy));
        float under = 50.0;
        #if UNITY_REVERSED_Z
        if (depth > 0.0000001)
        #else
        if (depth < 0.9999999)
        #endif
        {
            PositionInputs pin = GetPositionInput(i.positionCS.xy, _ScreenSize.zw, depth, UNITY_MATRIX_I_VP, UNITY_MATRIX_V);
            under = max(0.0, (length(pin.positionWS) - dist) * max(dot(v, up), 0.05));   // vertical depth
        }
        float shore = pow(1.0 - saturate(under / 3.0), 2.0);           // shallows: the last few metres of water toward the beach
        float spec = pow(saturate(dot(r, sun)), 600.0) * 60.0 + pow(saturate(dot(r, sun)), 30.0) * 1.2;
        float3 sunLight = _SunCol.rgb * saturate(dot(up, sun));

        float3 body = _Deep.rgb * (sunLight * 0.35 + _Sky.rgb * 0.4);
        body = lerp(body, _Shallow.rgb * (sunLight * 0.16 + _Sky.rgb * 0.25), shore * 0.85);   // turquoise shallows
        float through = saturate(i.crest * 1.2 + 0.2) * pow(saturate(dot(-v, sun) * 0.5 + 0.5), 2.0);
        body += _Shallow.rgb * through * sunLight * 0.12;                        // light through the wave tops

        float foamNoise = sin(dot(g, float3(37.0, 41.0, 43.0)) + _Time.y * 0.7);   // from the wave field itself, so it never jumps
        float foam = saturate((i.crest - (0.55 - _Rough * 0.25)) * 3.0) * saturate(foamNoise * 0.5 + 0.7);
        float3 col = lerp(body, sky * day + 0.02, fres) + _SunCol.rgb * spec * day;
        float shoreFoam = (1.0 - smoothstep(0.08, 0.45, under)) * saturate(foamNoise * 0.4 + 0.8);   // surf line where the sea floor meets the surface
        foam = max(foam, shoreFoam);
        col = lerp(col, (sunLight * 0.3 + _Sky.rgb * 0.5) * 0.9, foam * 0.85);

        float edge = 1.0 - smoothstep(_Fade * 0.7, _Fade, i.patchR);          // melt into the painted sea far away
        float a = lerp(0.9, 1.0, fres) * edge * lerp(1.0, 0.72, shore * (1.0 - foam));   // see the sand through shallow water
        return float4(col, a);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Name "Ocean"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
