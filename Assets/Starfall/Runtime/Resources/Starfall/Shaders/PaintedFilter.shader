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
    // painted sky (sky pixels only): inside a planet's air a golden-hour gradient, sun glow and painted cumulus;
    // in space a richer nebula. Set by CinematicLook every frame.
    float4 _SunDir;        // xyz world direction to the star
    float4 _Up;            // xyz local up on the planet
    float4 _Right;         // xyz planet-fixed tangent, w unused
    float4 _SkyK;          // x = air (0 space .. 1 ground), y = day 0..1, z = cloud cover 0..1, w = space sky boost
    float4 _SkyTint;       // planet air colour
    float4 _CloudOff;      // xy camera offset along the tangent plane in cloud units (wrapped to 256)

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

    // value noise that tiles with period 'per' lattice cells (so the wrapped camera offset never jumps)
    float VNoise(float2 p, float per)
    {
        float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f);
        float2 i0 = i - per * floor(i / per), i1 = (i + 1) - per * floor((i + 1) / per);
        float a = Hash(i0), b = Hash(float2(i1.x, i0.y)), c = Hash(float2(i0.x, i1.y)), d = Hash(i1);
        return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
    }
    float Fbm(float2 p)
    {
        float s = 0, a = 0.5, per = 256;
        [unroll] for (int k = 0; k < 5; k++) { s += a * VNoise(p, per); p = p * 2.0 + 17.3; per *= 2; a *= 0.5; }
        return s / 0.97;
    }

    // golden-hour sky with sun glow and painted cumulus (display colours: the pass runs after tone mapping)
    float3 PaintSky(float3 col, float3 dir)
    {
        float air = _SkyK.x, day = _SkyK.y;
        float3 up = _Up.xyz, sun = _SunDir.xyz;
        float g = dot(dir, up), sd = dot(dir, sun);
        float sunUp = dot(sun, up);
        float low = 1.0 - saturate(sunUp * 2.5);                    // 1 near sunrise/sunset: warmer, redder
        // gradient: violet-blue zenith, warm gold horizon toward the sun, rose-lilac away from it
        float3 zen = lerp(float3(0.16, 0.30, 0.78), _SkyTint.rgb * 0.7, 0.15);
        float3 horSun = lerp(float3(1.0, 0.84, 0.60), float3(1.0, 0.62, 0.36), low);
        float3 horAway = float3(0.96, 0.78, 0.74);   // peach-rose
        float3 hor = lerp(horAway, horSun, saturate(sd * 0.5 + 0.5));
        float h = saturate(g);
        float3 sky = lerp(hor, zen, pow(h, 0.35));
        sky += float3(1.0, 0.78, 0.48) * pow(saturate(sd), 10.0) * (0.45 + 0.4 * low);
        sky += float3(1.0, 0.95, 0.85) * pow(saturate(sd), 300.0) * 1.5;
        // keep what the real sky shows (moons, rings, stars) faintly through the paint
        float3 painted = lerp(col, sky, 0.85) + max(col - sky, 0) * 0.5;
        // night: deep violet, the real stars stay
        float3 night = col * 0.9 + float3(0.03, 0.035, 0.09) * (1.0 - h * 0.5);
        float3 res = lerp(night, painted, day);

        // painted cumulus on a dome ~1.5 km up, drifting with the camera
        if (g > 0.0 && _SkyK.z > 0.001)
        {
            float3 fwd = normalize(cross(_Right.xyz, up)), rt = normalize(cross(up, fwd));
            float2 t = float2(dot(dir, rt), dot(dir, fwd)) / (g + 0.22);   // curved dome: less streaking at the horizon
            float2 q = t * 0.38 + _CloudOff.xy;
            float n = Fbm(q);
            float cov = lerp(0.72, 0.42, _SkyK.z);
            float dens = smoothstep(cov, cov + 0.12, n);   // firm painted edges, puffy cumulus
            // self-shadow: density a little toward the sun
            float2 st = float2(dot(sun, rt), dot(sun, fwd));
            float n2 = Fbm(q + normalize(st + 1e-4) * 0.12);
            float lit = saturate((n - n2) * 9.0 + 0.5 + (n - cov) * 1.5);
            float3 cLit = lerp(float3(1.0, 0.93, 0.80), float3(1.0, 0.74, 0.50), low);
            float3 cShade = float3(0.52, 0.50, 0.72);
            float3 cc = lerp(cShade, cLit, lit);
            cc += float3(1.0, 0.80, 0.55) * pow(saturate(sd), 6.0) * 0.5 * (1.0 - dens * 0.5);   // silver lining near the sun
            cc = lerp(float3(0.10, 0.10, 0.20) + cc * 0.08, cc, day);                           // dim and blue by night
            float fade = smoothstep(0.0, 0.06, g);
            cc = lerp(lerp(hor, cc, 0.55), cc, smoothstep(0.0, 0.3, g));   // far clouds melt into the horizon glow
            res = lerp(res, cc, dens * fade * 0.92);
        }
        return lerp(col, res, air);
    }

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
        else
        {
            // ---- sky pixels: painted sky inside the air, richer nebulae in space
            float3 pw = ComputeWorldSpacePosition(varyings.positionCS.xy * _ScreenSize.zw, 0.5, UNITY_MATRIX_I_VP);
            float3 dir = -GetWorldSpaceNormalizeViewDir(pw);
            if (_SkyK.x > 0.001) col = PaintSky(col, dir);
            float sp = _SkyK.w * (1.0 - _SkyK.x);
            if (sp > 0.001)
            {
                float l = dot(col, float3(0.299, 0.587, 0.114));
                float3 rich = max(lerp(l.xxx, col, 1.45) * 1.25, 0);
                rich = rich / (1.0 + max(rich - 1.0, 0));   // soft shoulder so bright stars do not clip harshly
                col = lerp(col, rich, sp);
            }
        }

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
