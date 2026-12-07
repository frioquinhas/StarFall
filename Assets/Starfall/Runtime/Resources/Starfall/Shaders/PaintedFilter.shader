// Full-screen "painted film" pass (HDRP custom pass, after post-processing). Turns the clean 3D render into
// something closer to a hand-painted adventure film frame, while keeping it rich and readable:
//  - a Kuwahara brush filter (4 quadrants, picks the calmest one): flat areas become soft painted strokes, edges
//    stay crisp; blended with the original so detail survives
//  - warm ink lines on depth silhouettes and creases, fading with distance (drawn-look outlines)
//  - a faint canvas grain
// Sky pixels (no depth) only get the brush and grain, so stars and nebulae stay sharp-ish.
Shader "Starfall/PaintedFilter"
{
    Properties
    {
        _Brush ("Brush blend 0..1", Float) = 0.7
        _Radius ("Brush radius (px at 1080p)", Float) = 3
        _Ink ("Ink strength 0..1", Float) = 0.55
        _InkFar ("Ink fade distance (m)", Float) = 350
        _Grain ("Canvas grain", Float) = 0.035
        _Haze ("Haze colour (a = strength)", Color) = (0, 0, 0, 0)
        _HazeDensity ("Haze density (1/m)", Float) = 0.0004
    }
    HLSLINCLUDE

    #pragma vertex Vert
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch switch2

    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"

    float _Brush;
    float _Radius;
    float _Ink;
    float _InkFar;
    float _Grain;
    TEXTURE2D_X(_PaintSrc);
    float4 _Haze;          // rgb display colour, a = strength (0 in space)
    float _HazeDensity;    // 1 / distance (m)

    float3 Col(int2 p)
    {
        p = clamp(p, int2(0, 0), int2(_ScreenSize.xy) - 1);
        return LOAD_TEXTURE2D_X_LOD(_PaintSrc, uint2(p), 0).rgb;
    }

    float Lin(int2 p)
    {
        p = clamp(p, int2(0, 0), int2(_ScreenSize.xy) - 1);
        float d = LoadCameraDepth(uint2(p));
        return d <= 0.0000001 ? 1e7 : LinearEyeDepth(d, _ZBufferParams);
    }

    float Hash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }

    // mean and luminance variance of one (r+1)x(r+1) quadrant, sampled every 'step' pixels
    void Quadrant(int2 c, int2 dir, int r, int step, out float3 mean, out float var)
    {
        float3 s = 0; float l = 0, l2 = 0; float n = 0;
        [loop] for (int y = 0; y <= r; y += step)
        [loop] for (int x = 0; x <= r; x += step)
        {
            float3 v = Col(c + int2(x * dir.x, y * dir.y));
            float lu = dot(v, float3(0.299, 0.587, 0.114));
            s += v; l += lu; l2 += lu * lu; n += 1;
        }
        mean = s / n;
        float m = l / n;
        var = l2 / n - m * m;
    }

    float4 FullScreenPass(Varyings varyings) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varyings);
        int2 p = int2(varyings.positionCS.xy);
        float3 src = Col(p);

        // ---- brush: Kuwahara, radius scaled with resolution (sampled sparsely when the radius is large)
        int r = (int)clamp(round(_Radius * _ScreenSize.y / 1080.0), 1, 8);
        int step = r > 4 ? 2 : 1;
        float3 m0, m1, m2, m3; float v0, v1, v2, v3;
        Quadrant(p, int2(-1, -1), r, step, m0, v0);
        Quadrant(p, int2( 1, -1), r, step, m1, v1);
        Quadrant(p, int2(-1,  1), r, step, m2, v2);
        Quadrant(p, int2( 1,  1), r, step, m3, v3);
        // soft selection (weights ~ 1/var^k) so strokes blend instead of popping between quadrants
        float4 w = 1.0 / pow(max(float4(v0, v1, v2, v3), 1e-5) * 400.0 + 1.0, 4.0);
        float3 brush = (m0 * w.x + m1 * w.y + m2 * w.z + m3 * w.w) / max(dot(w, 1), 1e-5);
        float3 col = lerp(src, brush, saturate(_Brush));

        // ---- ink: depth discontinuities relative to distance
        float dc = Lin(p);
        int o = (int)max(1.0, round(_ScreenSize.y / 900.0));   // ~1.5-2 px lines at 1080p-1440p
        float dl = Lin(p + int2(-o, 0)), dr = Lin(p + int2(o, 0)), du = Lin(p + int2(0, o)), dd = Lin(p + int2(0, -o));
        float near = min(dc, min(min(dl, dr), min(du, dd)));
        // ---- aerial haze inside a planet's air (sky pixels are left to the sky dome)
        if (dc < 1e6) col = lerp(col, _Haze.rgb, (1.0 - exp(-dc * _HazeDensity)) * _Haze.a);

        if (near < 1e6)
        {
            // second difference catches creases (folds, plank edges), first difference catches silhouettes
            float lap = abs(dl + dr + du + dd - 4.0 * dc) / near;
            float grad = max(abs(dl - dr), abs(du - dd)) / near;
            float edge = saturate((max(lap * 0.6, grad) - 0.035) * 6.0);
            float fade = saturate(1.0 - near / max(_InkFar, 1.0));
            fade *= fade;
            float ink = edge * fade * saturate(_Ink);
            // warm sepia ink, never pure black: it multiplies the paint underneath
            col = lerp(col, col * float3(0.32, 0.24, 0.22), ink);
        }

        // ---- canvas grain: a fixed weave plus fine fibre noise (screen space, does not crawl)
        float2 q = varyings.positionCS.xy * (1080.0 / _ScreenSize.y);
        float weave = sin(q.x * 1.9) * sin(q.y * 1.9) * 0.5;
        float fibre = Hash(floor(q * 0.5)) - 0.5;
        float lum = dot(col, float3(0.299, 0.587, 0.114));
        col *= 1.0 + (weave * 0.35 + fibre) * _Grain * saturate(lum * 3.0);

        return float4(col, 1);
    }

    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        Pass
        {
            Name "Custom Pass 0"
            ZWrite Off
            ZTest Always
            Blend Off
            Cull Off
            HLSLPROGRAM
                #pragma fragment FullScreenPass
            ENDHLSL
        }
    }
    Fallback Off
}
