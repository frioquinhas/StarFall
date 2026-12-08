// Procedural textures painted on the CPU. Heavy pixel work runs on worker threads;
// only the final upload to the GPU happens on the main thread.
using System;
using System.Threading.Tasks;
using Starfall.Core;
using UnityEngine;

namespace Starfall.Gen
{
    public sealed class PlanetPixels { public int W, H; public Color32[] Albedo, Mask, Emissive, Clouds; }

    public static class TextureGen
    {
        static Color32 C(float r, float g, float b, float a = 255) => new Color32((byte)Mathf.Clamp(r, 0, 255), (byte)Mathf.Clamp(g, 0, 255), (byte)Mathf.Clamp(b, 0, 255), (byte)Mathf.Clamp(a, 0, 255));

        internal static Vector3 Ramp((float t, Vector3 c)[] stops, float t)
        {
            t = Mathf.Clamp01(t);
            for (int i = 1; i < stops.Length; i++)
                if (t <= stops[i].t) { var a = stops[i - 1]; var b = stops[i]; float k = (t - a.t) / Mathf.Max(1e-5f, b.t - a.t); return Vector3.Lerp(a.c, b.c, k); }
            return stops[^1].c;
        }
        static (float, Vector3) S(float t, float r, float g, float b) => (t, new Vector3(r, g, b));

        internal static (float, Vector3)[] Palette(PlanetType t) => t switch
        {
            PlanetType.Oceanico => new[] { S(0, 8, 30, 70), S(.55f, 25, 90, 150), S(.618f, 60, 160, 180), S(.6205f, 215, 200, 150), S(.6245f, 92, 128, 50), S(.74f, 72, 112, 42), S(.86f, 112, 96, 70), S(1, 240, 240, 240) },   // land: thin beach, then grass and warm earth (sea level .62)
            PlanetType.Verdejante => new[] { S(0, 10, 40, 90), S(.47f, 30, 100, 160), S(.5f, 200, 190, 130), S(.56f, 70, 140, 60), S(.75f, 40, 90, 40), S(.85f, 120, 100, 80), S(1, 250, 250, 250) },
            PlanetType.Desertico => new[] { S(0, 120, 60, 30), S(.12f, 150, 90, 50), S(.3f, 210, 150, 90), S(.6f, 235, 190, 120), S(.8f, 180, 110, 70), S(1, 250, 220, 170) },
            PlanetType.Gelado => new[] { S(0, 40, 80, 120), S(.35f, 90, 140, 180), S(.4f, 200, 225, 240), S(.7f, 235, 245, 255), S(1, 255, 255, 255) },
            PlanetType.Vulcanico => new[] { S(0, 20, 15, 15), S(.4f, 50, 35, 30), S(.7f, 80, 55, 45), S(1, 130, 100, 85) },
            PlanetType.Exotico => new[] { S(0, 30, 10, 60), S(.42f, 60, 40, 140), S(.45f, 80, 220, 200), S(.55f, 200, 80, 170), S(.75f, 250, 150, 90), S(1, 255, 230, 250) },
            _ => new[] { S(0, 60, 58, 55), S(.5f, 110, 104, 98), S(1, 170, 165, 155) },
        };

        // Equirectangular maps. Mask holds metallic (R), occlusion (G), detail (B), smoothness (A) for the HDRP mask map.
        // Cloud weather pattern from Pedro's map (Resources/Starfall/Planets/NuvensMapa), sampled on worker threads:
        // load it on the main thread first (LoadCloudMap). Each planet takes it shifted and mirrored by its seed.
        static float[] cloudMap; static int cloudW, cloudH;
        public static void LoadCloudMap()
        {
            if (cloudMap != null) return;
            try
            {
                var t = Resources.Load<Texture2D>("Starfall/Planets/NuvensMapa");
                if (t == null) return;
                if (!t.isReadable)
                {
                    // imported before its import settings existed: copy it through the GPU
                    var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32);
                    Graphics.Blit(t, rt); var prev = RenderTexture.active; RenderTexture.active = rt;
                    var copy = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false);
                    copy.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); copy.Apply(false);
                    RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
                    t = copy;
                }
                var px = t.GetPixels32(); cloudW = t.width; cloudH = t.height;
                var m = new float[px.Length]; for (int i = 0; i < px.Length; i++) m[i] = px[i].r / 255f;
                cloudMap = m;
            }
            catch (Exception e) { Debug.LogWarning("[Starfall] mapa de nuvens: " + e.Message); }
        }

        public static PlanetPixels PlanetSync(string seed, PlanetInfo P, int W = 1024)
        {
            int H = W / 2;
            var n = new Noise(Rng.Stream(seed, "pnoise" + P.Index));
            var n2 = new Noise(Rng.Stream(seed, "pnoise2" + P.Index));
            var cn = new Noise(Rng.Stream(seed, "clouds" + P.Index));
            var T = SystemGenerator.Types[P.Type];
            var pal = Palette(P.Type);
            float hk = 1 + P.Hue * .12f;
            var bands = new[] { new Vector3(233, 199, 154), new Vector3(185, 118, 74), new Vector3(242, 226, 198), new Vector3(138, 90, 60), new Vector3(216, 165, 107) };
            for (int i = 0; i < bands.Length; i++) bands[i] = new Vector3(bands[i].x * (2 - hk), bands[i].y * (2 - hk), bands[i].z * hk);
            var px = new PlanetPixels { W = W, H = H, Albedo = new Color32[W * H], Mask = new Color32[W * H] };
            bool volcanic = P.Type == PlanetType.Vulcanico, gas = P.Type == PlanetType.Gasoso;
            if (volcanic) px.Emissive = new Color32[W * H];
            if (T.Clouds > 0) px.Clouds = new Color32[W * H];
            var cmap = cloudMap; var crng = Rng.Stream(seed, "cloudmap" + P.Index);
            float cOff = crng.Next(); bool cFlipU = crng.Chance(.5f), cFlipV = crng.Chance(.5f);

            Parallel.For(0, H, y =>
            {
                float lat = (y / (float)H - .5f) * Mathf.PI, cl = Mathf.Cos(lat), sl = Mathf.Sin(lat);
                for (int x = 0; x < W; x++)
                {
                    float lon = x / (float)W * Mathf.PI * 2, dx = cl * Mathf.Cos(lon), dy = sl, dz = cl * Mathf.Sin(lon);
                    int o = y * W + x;
                    Vector3 c; float smooth = .15f, detail = 0;   // detail: HDRP detail-map mask (land only)
                    if (gas)
                    {
                        float warp = n.Fbm(dx * 2, dy * 2, dz * 2, 4) * .6f;
                        float b = (dy * 4 + warp + n.Fbm(dx * 6, dy * 30, dz * 6, 3) * .25f) * 1.6f;
                        float k = (Mathf.Sin(b * 3) * .5f + .5f) * (bands.Length - 1); int i0 = (int)k; float f = k - i0;
                        c = Vector3.Lerp(bands[i0], bands[Math.Min(bands.Length - 1, i0 + 1)], f);
                        float storm = Mathf.Max(0, 1 - new Vector3(dx - .6f, dy + .25f, dz - .6f).magnitude * 4.5f);
                        c = Vector3.Lerp(c, new Vector3(200, 90, 60), storm);
                        smooth = .35f;
                    }
                    else
                    {
                        float h = n.Fbm(dx * 1.8f, dy * 1.8f, dz * 1.8f, 7) * .9f + .5f;
                        h += Mathf.Abs(n2.Fbm(dx * 5, dy * 5, dz * 5, 4)) * .15f - .07f;
                        if (P.Type == PlanetType.Desertico) h += Mathf.Sin(dx * 40 + n2.Sample(dx * 6, dy * 6, dz * 6) * 8) * .025f;
                        c = Ramp(pal, h);
                        float polar = Mathf.Abs(dy) + n2.Sample(dx * 8, dy * 8, dz * 8) * .08f;
                        if ((P.Type == PlanetType.Verdejante || P.Type == PlanetType.Oceanico) && polar > .82f) c = new Vector3(240, 245, 250);
                        bool water = h < T.Sea;
                        smooth = water ? .88f : .12f; detail = water ? 0 : 1;
                        c = new Vector3(c.x * hk, c.y, c.z * (2 - hk));
                        if (volcanic) { float crack = Mathf.Max(0, 1 - Mathf.Abs(n2.Fbm(dx * 4, dy * 4, dz * 4, 4)) * 9); px.Emissive[o] = C(255 * crack, 90 * crack, 20 * crack); }
                    }
                    px.Albedo[o] = C(c.x, c.y, c.z);
                    px.Mask[o] = C(0, 255, detail * 255, smooth * 255);
                    if (px.Clouds != null)
                    {
                        float v = cn.Fbm(dx * 3 + cn.Sample(dx, sl * 4, dz) * 1.2f, sl * 6, dz * 3, 6) + .5f;
                        // patchy, crisp-edged cumulus (from orbit the old soft x3 ramp read as one cream sheet) in a
                        // slightly grey white that the HDR sun can't clip
                        float a = Mathf.Clamp01((v - (1 - T.Clouds * .8f)) * 7);
                        if (cmap != null)
                        {
                            // real weather swirls, shifted and mirrored per planet, over the procedural patches
                            float mu = x / (float)W + cOff; if (cFlipU) mu = -mu; mu -= Mathf.Floor(mu);
                            float mv = y / (float)H; if (cFlipV) mv = 1 - mv;
                            float w = cmap[Math.Min(cloudH - 1, (int)(mv * cloudH)) * cloudW + Math.Min(cloudW - 1, (int)(mu * cloudW))];
                            a = Mathf.Clamp01(Mathf.Max(a * .6f, w * 1.15f * Mathf.Clamp01(T.Clouds * 2f)));
                        }
                        px.Clouds[o] = C(215, 218, 225, a * 225);
                    }
                }
            });
            return px;
        }

        public static Texture2D Upload(Color32[] pixels, int w, int h, bool srgb, TextureWrapMode wrapU = TextureWrapMode.Repeat)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, !srgb) { wrapModeU = wrapU, wrapModeV = TextureWrapMode.Clamp, anisoLevel = 8, filterMode = FilterMode.Trilinear };
            t.SetPixels32(pixels); t.Apply(true, true);
            return t;
        }

        // Painted sky cubemap: see Starfall.Flight.SkyPainter (point stars are geometry, in SpaceDressing).
        public static Color[][] SkyFacesSync(StarSystem sys, int size) => Starfall.Flight.SkyPainter.Faces(sys, size);

        public static Cubemap UploadCube(Color[][] faces, int size)
        {
            var cube = new Cubemap(size, TextureFormat.RGBAHalf, true);
            for (int f = 0; f < 6; f++) cube.SetPixels(faces[f], (CubemapFace)f);
            cube.Apply(true, true);
            return cube;
        }

        // Unity cubemap face order: +X, -X, +Y, -Y, +Z, -Z. u,v in -1..1 with v down the image.
        static Vector3 FaceDir(int f, float u, float v)
        {
            Vector3 d = f switch
            {
                0 => new Vector3(1, -v, -u),
                1 => new Vector3(-1, -v, u),
                2 => new Vector3(u, 1, v),
                3 => new Vector3(u, -1, -v),
                4 => new Vector3(u, -v, 1),
                _ => new Vector3(-u, -v, -1),
            };
            return d.normalized;
        }
        static bool DirToFace(Vector3 d, out int f, out float u, out float v)
        {
            float ax = Mathf.Abs(d.x), ay = Mathf.Abs(d.y), az = Mathf.Abs(d.z);
            if (ax >= ay && ax >= az) { if (d.x > 0) { f = 0; u = -d.z / ax; v = -d.y / ax; } else { f = 1; u = d.z / ax; v = -d.y / ax; } }
            else if (ay >= az) { if (d.y > 0) { f = 2; u = d.x / ay; v = d.z / ay; } else { f = 3; u = d.x / ay; v = -d.z / ay; } }
            else { if (d.z > 0) { f = 4; u = d.x / az; v = -d.y / az; } else { f = 5; u = -d.x / az; v = -d.y / az; } }
            return true;
        }

        public static Texture2D Radial(Color inner, Color mid, float midAt = .3f, int size = 256)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float d = Mathf.Min(1, new Vector2(x - size / 2f + .5f, y - size / 2f + .5f).magnitude / (size / 2f));
                Color c = d < midAt ? Color.Lerp(inner, mid, d / midAt) : Color.Lerp(mid, new Color(mid.r, mid.g, mid.b, 0), (d - midAt) / (1 - midAt));
                // premultiplied: additive glows ignore alpha, so the colour itself must fade to black at the edge
                px[y * size + x] = new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
            }
            return Upload(px, size, size, true, TextureWrapMode.Clamp);
        }

        static Texture2D wood;
        public static Texture2D Wood()
        {
            if (wood) return wood;
            const int S = 512; var px = new Color32[S * S]; var r = Rng.Stream("wood", "w"); var nz = new Noise(r);
            for (int plank = 0; plank < 16; plank++)
            {
                float l = 40 + r.Next() * 22, hue = 24 + r.Next() * 8;
                var baseC = Color.HSVToRGB(hue / 360f, .5f + r.Next() * .12f, l * .55f / 100f * 1.6f);
                float seamX = r.Next() * 120;
                for (int y = plank * 32; y < plank * 32 + 32; y++) for (int x = 0; x < S; x++)
                {
                    float grain = nz.Fbm(x * .01f, y * .35f, plank, 4) * .35f;
                    var c = baseC * (1 + grain);
                    if (y % 32 < 2) c *= .25f;
                    float sx = (x - seamX) % 180; if (sx >= 0 && sx < 2) c *= .25f;
                    c.a = 1; px[y * S + x] = c;
                }
            }
            return wood = Upload(px, S, S, true);
        }

        // Solar sail cloth: base colour, optional faction stripe, and gold filigree cells that catch starlight.
        public static Texture2D Sail(Color baseCol, Color? stripe)
        {
            const int S = 256; var px = new Color32[S * S];
            for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                float t = y / (float)S;
                Color c = Color.Lerp(baseCol * new Color(.82f, .72f, .6f), baseCol * 1.1f, t);
                if (stripe.HasValue && ((y > 100 && y < 135) || (y > 150 && y < 159))) c = stripe.Value;
                if (x % 32 == 0) c *= .6f;
                float cell = Mathf.Abs(((y + 8) % 16) - 8 + 3 * Mathf.Sin(x % 32 / 32f * Mathf.PI)); if (cell < .8f) c = Color.Lerp(c, new Color(1, .95f, .75f), .45f);
                if (y < 5 || y > S - 6) c *= .35f;
                c.a = 1; px[y * S + x] = c;
            }
            return Upload(px, S, S, true, TextureWrapMode.Clamp);
        }
    }
}
