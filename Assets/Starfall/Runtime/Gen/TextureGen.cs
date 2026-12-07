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

        static Vector3 Ramp((float t, Vector3 c)[] stops, float t)
        {
            t = Mathf.Clamp01(t);
            for (int i = 1; i < stops.Length; i++)
                if (t <= stops[i].t) { var a = stops[i - 1]; var b = stops[i]; float k = (t - a.t) / Mathf.Max(1e-5f, b.t - a.t); return Vector3.Lerp(a.c, b.c, k); }
            return stops[^1].c;
        }
        static (float, Vector3) S(float t, float r, float g, float b) => (t, new Vector3(r, g, b));

        static (float, Vector3)[] Palette(PlanetType t) => t switch
        {
            PlanetType.Oceanico => new[] { S(0, 8, 30, 70), S(.55f, 25, 90, 150), S(.62f, 60, 160, 180), S(.64f, 220, 205, 150), S(.72f, 70, 140, 70), S(1, 240, 240, 240) },
            PlanetType.Verdejante => new[] { S(0, 10, 40, 90), S(.47f, 30, 100, 160), S(.5f, 200, 190, 130), S(.56f, 70, 140, 60), S(.75f, 40, 90, 40), S(.85f, 120, 100, 80), S(1, 250, 250, 250) },
            PlanetType.Desertico => new[] { S(0, 120, 60, 30), S(.12f, 150, 90, 50), S(.3f, 210, 150, 90), S(.6f, 235, 190, 120), S(.8f, 180, 110, 70), S(1, 250, 220, 170) },
            PlanetType.Gelado => new[] { S(0, 40, 80, 120), S(.35f, 90, 140, 180), S(.4f, 200, 225, 240), S(.7f, 235, 245, 255), S(1, 255, 255, 255) },
            PlanetType.Vulcanico => new[] { S(0, 20, 15, 15), S(.4f, 50, 35, 30), S(.7f, 80, 55, 45), S(1, 130, 100, 85) },
            PlanetType.Exotico => new[] { S(0, 30, 10, 60), S(.42f, 60, 40, 140), S(.45f, 80, 220, 200), S(.55f, 200, 80, 170), S(.75f, 250, 150, 90), S(1, 255, 230, 250) },
            _ => new[] { S(0, 60, 58, 55), S(.5f, 110, 104, 98), S(1, 170, 165, 155) },
        };

        // Equirectangular maps. Mask holds metallic (R), occlusion (G), detail (B), smoothness (A) for the HDRP mask map.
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

            Parallel.For(0, H, y =>
            {
                float lat = (y / (float)H - .5f) * Mathf.PI, cl = Mathf.Cos(lat), sl = Mathf.Sin(lat);
                for (int x = 0; x < W; x++)
                {
                    float lon = x / (float)W * Mathf.PI * 2, dx = cl * Mathf.Cos(lon), dy = sl, dz = cl * Mathf.Sin(lon);
                    int o = y * W + x;
                    Vector3 c; float smooth = .15f;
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
                        smooth = water ? .88f : .12f;
                        c = new Vector3(c.x * hk, c.y, c.z * (2 - hk));
                        if (volcanic) { float crack = Mathf.Max(0, 1 - Mathf.Abs(n2.Fbm(dx * 4, dy * 4, dz * 4, 4)) * 9); px.Emissive[o] = C(255 * crack, 90 * crack, 20 * crack); }
                    }
                    px.Albedo[o] = C(c.x, c.y, c.z);
                    px.Mask[o] = C(0, 255, 0, smooth * 255);
                    if (px.Clouds != null)
                    {
                        float v = cn.Fbm(dx * 3 + cn.Sample(dx, sl * 4, dz) * 1.2f, sl * 6, dz * 3, 6) + .5f;
                        float a = Mathf.Clamp01((v - (1 - T.Clouds)) * 3);
                        px.Clouds[o] = C(255, 255, 255, a * 240);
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

        // Painted nebula sky as a cubemap, in the warm-gold / violet / teal fantasy palette of the system.
        // Domain-warped billowing clouds lit from a bright "heart" in the galactic band, glowing filaments, dark dust lanes,
        // cool teal haze far from the heart, star clusters, and the brightest stars with four-point diffraction spikes.
        public static Color[][] SkyFacesSync(StarSystem sys, int size)
        {
            var n = new Noise(Rng.Stream(sys.Seed, "sky"));
            var n2 = new Noise(Rng.Stream(sys.Seed, "sky2"));
            var n3 = new Noise(Rng.Stream(sys.Seed, "sky3"));
            var A = sys.NebulaPalette[0]; var B = sys.NebulaPalette[1]; var Cc = sys.NebulaPalette[2];
            var band = sys.NebulaBand;
            var heart = Vector3.Cross(band, Mathf.Abs(band.y) < .9f ? Vector3.up : Vector3.right).normalized;
            heart = (heart + band * .15f).normalized;
            var deep = new Color(.018f, .014f, .05f); var indigo = new Color(.06f, .04f, .16f); var teal = new Color(.12f, .5f, .58f);
            var hot = Color.Lerp(A, Color.white, .55f);
            var faces = new Color[6][];
            for (int f = 0; f < 6; f++) faces[f] = new Color[size * size];

            Parallel.For(0, 6 * size, row =>
            {
                int f = row / size, y = row % size; var px = faces[f];
                for (int x = 0; x < size; x++)
                {
                    var d = FaceDir(f, (x + .5f) / size * 2 - 1, (y + .5f) / size * 2 - 1);
                    float bd = Vector3.Dot(d, band);
                    float bandK = Mathf.Exp(-bd * bd * 5f);
                    float hk = Mathf.Max(0, Vector3.Dot(d, heart)); float heartK = hk * hk * hk;
                    // two-level domain warp gives the billowing, folded look
                    float wx = n.Fbm(d.x * 1.3f + 3.1f, d.y * 1.3f, d.z * 1.3f, 2), wy = n2.Fbm(d.x * 1.3f, d.y * 1.3f + 7.7f, d.z * 1.3f, 2), wz = n3.Fbm(d.x * 1.3f, d.y * 1.3f, d.z * 1.3f + 1.9f, 2);
                    float qx = d.x * 2f + wx * 1.7f, qy = d.y * 2f + wy * 1.7f, qz = d.z * 2f + wz * 1.7f;
                    float dens = n.Fbm(qx, qy, qz, 6);
                    float cloud = Mathf.Max(0, dens + .08f + bandK * .32f + heartK * .2f);
                    cloud = Mathf.Pow(Mathf.Min(1.5f, cloud * 1.7f), 1.5f);
                    // fake lighting: compare with the density a little closer to the heart (bright rims facing it)
                    var tl = (heart - d) * .09f;
                    float dens2 = n.Fbm(qx + tl.x * 2f, qy + tl.y * 2f, qz + tl.z * 2f, 4);
                    float lit = Mathf.Clamp01((dens - dens2) * 7f + .45f);
                    float hue = Mathf.Clamp01(n2.Fbm(qx * .6f, qy * .6f, qz * .6f, 3) * 1.8f + .5f);
                    float third = Mathf.Clamp01(n3.Fbm(qx * .5f + 5, qy * .5f, qz * .5f, 2) * 2f + .3f);
                    var body = Color.Lerp(Color.Lerp(B, A, hue * hue * (3 - 2 * hue)), Cc, third * .55f);
                    var col = deep + indigo * (.55f + .6f * bandK)
                              + body * cloud * (.45f + 1.5f * bandK) * (.45f + lit * 1.0f)
                              + A * heartK * cloud * 2.6f
                              + hot * heartK * heartK * (.6f + cloud);
                    float fl = 1 - Mathf.Abs(n3.Fbm(qx * 3, qy * 3, qz * 3, 3)) * 2.2f;
                    if (fl > 0) col += hot * (fl * fl * fl * fl) * cloud * (.4f + bandK) * .9f;
                    float tealK = Mathf.Max(0, n3.Fbm(d.x * 1.1f, d.y * 1.1f, d.z * 1.1f, 3) + .1f) * (1 - hk);
                    col += teal * tealK * (.15f + cloud * .9f) * .9f;
                    float dust = Mathf.Max(0, n2.Fbm(d.x * 5 + wx, d.y * 5 + wy, d.z * 5 + wz, 4)) * bandK;
                    col *= Mathf.Max(.12f, 1 - dust * 2.2f);
                    col.a = 1;
                    px[y * size + x] = col;
                }
            });

            // stars: a uniform field plus clusters along the band and around the heart
            var sr = Rng.Stream(sys.Seed, "stars");
            const int field = 11000, cluster = 3500;
            var dirs = new Vector3[field + cluster]; var mags = new float[field + cluster]; var tints = new Color[field + cluster];
            for (int i = 0; i < dirs.Length; i++)
            {
                Vector3 dd;
                if (i < field) { float u = sr.Next() * 2 - 1, th = sr.Next() * Mathf.PI * 2, rr = Mathf.Sqrt(1 - u * u); dd = new Vector3(rr * Mathf.Cos(th), u, rr * Mathf.Sin(th)); }
                else { var c = sr.Chance(.5f) ? heart : Vector3.Cross(band, heart) * (sr.Chance(.5f) ? 1 : -1); dd = (c + new Vector3(sr.Range(-1, 1), sr.Range(-1, 1), sr.Range(-1, 1)) * .45f).normalized; dd = (dd - band * Vector3.Dot(dd, band) * .7f).normalized; }
                dirs[i] = dd;
                mags[i] = Mathf.Pow(sr.Next(), i < field ? 8 : 6);
                float t = sr.Next();
                tints[i] = t < .18f ? new Color(1f, .78f, .62f) : t < .38f ? new Color(.7f, .82f, 1f) : t < .45f ? new Color(1f, .6f, .75f) : new Color(1f, .98f, .94f);
            }
            Parallel.For(0, 6, f =>
            {
                var px = faces[f];
                for (int i = 0; i < dirs.Length; i++)
                {
                    if (!DirToFace(dirs[i], out int sf, out float su, out float sv) || sf != f) continue;
                    float cx = (su * .5f + .5f) * size, cy = (sv * .5f + .5f) * size;
                    float m = mags[i], rad = .55f + m * 2.4f, bright = .2f + m * 4.5f;
                    bool spikes = m > .78f; float spikeLen = rad * 14f;
                    int r = Mathf.CeilToInt(spikes ? spikeLen * 1.5f : rad * 2.5f);
                    for (int yy = -r; yy <= r; yy++)
                        for (int xx = -r; xx <= r; xx++)
                        {
                            int X = (int)cx + xx, Y = (int)cy + yy; if (X < 0 || Y < 0 || X >= size || Y >= size) continue;
                            float dx = X + .5f - cx, dy = Y + .5f - cy, dd = Mathf.Sqrt(dx * dx + dy * dy);
                            float fall = Mathf.Exp(-dd * dd / (rad * rad * .5f)) + (m > .5f ? .18f * Mathf.Exp(-dd / (rad * 2)) : 0);
                            if (spikes) fall += .5f * (Mathf.Exp(-Mathf.Abs(dx) / spikeLen * 3f) * Mathf.Exp(-dy * dy * 1.5f) + Mathf.Exp(-Mathf.Abs(dy) / spikeLen * 3f) * Mathf.Exp(-dx * dx * 1.5f));
                            px[Y * size + X] += tints[i] * bright * fall;
                        }
                }
            });
            return faces;
        }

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
