// The painted backdrop of a system, as a cubemap: deep, mostly dark space like a long-exposure photograph,
// a galactic band of unresolved stars with dark dust lanes and a warm core, and two or three distant
// emission nebulae in the system's fantasy palette. Point stars are NOT painted here: StarField draws them
// as geometry so they stay pin-sharp at any resolution.
using System.Threading.Tasks;
using Starfall.Core;
using Starfall.Gen;
using UnityEngine;

namespace Starfall.Flight
{
    public static class SkyPainter
    {
        /// <summary>Direction of the galaxy's bright core (shared with StarField so the stars crowd the same place).</summary>
        public static Vector3 GalacticCore(StarSystem sys)
        {
            var band = sys.NebulaBand;
            var core = Vector3.Cross(band, Mathf.Abs(band.y) < .9f ? Vector3.up : Vector3.right).normalized;
            return core;
        }

        /// <summary>How strongly a direction lies in the galactic band (1 on the plane, 0 far off it).</summary>
        public static float BandWeight(StarSystem sys, Vector3 d) { float bd = Vector3.Dot(d, sys.NebulaBand); return Mathf.Exp(-bd * bd * 22f); }

        struct Patch { public Vector3 Dir; public float Cos, Radius; public Color A, B, Rim; public float Gain; }

        public static Color[][] Faces(StarSystem sys, int size)
        {
            var n = new Noise(Rng.Stream(sys.Seed, "sky-v2"));
            var n2 = new Noise(Rng.Stream(sys.Seed, "sky-v2b"));
            var n3 = new Noise(Rng.Stream(sys.Seed, "sky-v2c"));
            var band = sys.NebulaBand; var core = GalacticCore(sys);
            var P0 = sys.NebulaPalette[0]; var P1 = sys.NebulaPalette[1]; var P2 = sys.NebulaPalette[2];
            var r = Rng.Stream(sys.Seed, "sky-patches");
            int np = r.Int(3, 4);
            var patches = new Patch[np];
            var cols = new[] { P0, P1, P2 };
            for (int i = 0; i < np; i++)
            {
                // nebulae sit near the band, like real star-forming regions, but not on top of each other
                Vector3 d = Vector3.zero;
                for (int t = 0; t < 20; t++)
                {
                    d = new Vector3(r.Range(-1, 1), r.Range(-1, 1), r.Range(-1, 1)).normalized;
                    d = (d - band * Vector3.Dot(d, band) * r.Range(.5f, .9f)).normalized;
                    bool clear = true; for (int j = 0; j < i; j++) if (Vector3.Dot(d, patches[j].Dir) > .55f) clear = false;
                    if (clear) break;
                }
                float rad = r.Range(22f, 50f) * Mathf.Deg2Rad;
                patches[i] = new Patch
                {
                    Dir = d, Radius = rad, Cos = Mathf.Cos(rad * 1.6f),
                    A = cols[i % 3], B = cols[(i + 1) % 3], Rim = cols[(i + 2) % 3] * .6f + Color.white * .4f, Gain = r.Range(.7f, 1.1f)
                };
            }

            var black = new Color(.0015f, .0016f, .0035f);
            var bandWarm = new Color(1f, .86f, .66f); var bandCool = new Color(.62f, .7f, 1f);
            var faces = new Color[6][];
            for (int f = 0; f < 6; f++) faces[f] = new Color[size * size];
            Parallel.For(0, 6 * size, row =>
            {
                int f = row / size, y = row % size; var px = faces[f];
                for (int x = 0; x < size; x++)
                {
                    var d = FaceDir(f, (x + .5f) / size * 2 - 1, (y + .5f) / size * 2 - 1);
                    var col = black;

                    // ---- galactic band ----
                    float bd = Vector3.Dot(d, band);
                    float wob = n.Fbm(d.x * 2.1f, d.y * 2.1f, d.z * 2.1f, 3) * .12f;
                    float bandK = Mathf.Exp(-(bd + wob) * (bd + wob) * 26f);
                    float coreK = Mathf.Pow(Mathf.Max(0, Vector3.Dot(d, core)), 6f);
                    if (bandK > .002f || coreK > .002f)
                    {
                        float cloud = Mathf.Clamp01(n2.Fbm(d.x * 6f, d.y * 6f, d.z * 6f, 5) * 1.4f + .55f);
                        // unresolved stars: fine grain that reads as countless distant suns
                        float grain = Mathf.Max(0, n3.Sample(d.x * 420f, d.y * 420f, d.z * 420f)) * .45f + Mathf.Max(0, n3.Sample(d.x * 160f + 9, d.y * 160f, d.z * 160f)) * .35f;
                        float glow = bandK * (.25f + .75f * cloud) * (.6f + grain) * (1 + coreK * 5f) + coreK * .5f * cloud;
                        // dark dust lanes split the band down the middle
                        float lane = 1 - Mathf.Abs(n.Fbm(d.x * 9f + 3, d.y * 9f, d.z * 9f, 4)) * 4f;
                        float laneK = Mathf.Clamp01(lane) * Mathf.Exp(-bd * bd * 90f);
                        float dust = Mathf.Clamp01(n2.Fbm(d.x * 14f, d.y * 14f, d.z * 14f + 5, 4) * 2f + .4f) * bandK;
                        glow *= Mathf.Max(.05f, 1 - laneK * 1.1f - dust * .35f);
                        var tint = Color.Lerp(bandCool, bandWarm, Mathf.Clamp01(coreK * 2.5f + cloud * .25f));
                        // gentle rose / blue drift along the band
                        tint.r *= 1 + .35f * Mathf.Sin(d.x * 3 + 1) * bandK; tint.b *= 1 + .35f * Mathf.Sin(d.z * 3 + 3) * bandK;
                        col += tint * glow * .09f;
                    }

                    // ---- emission nebulae ----
                    for (int i = 0; i < patches.Length; i++)
                    {
                        var p = patches[i];
                        float c = Vector3.Dot(d, p.Dir); if (c < p.Cos) continue;
                        float ang = Mathf.Acos(Mathf.Clamp(c, -1, 1)) / p.Radius;
                        float s = 3.2f / p.Radius * .25f;
                        float wx = n.Fbm(d.x * s + i * 7, d.y * s, d.z * s, 3), wy = n2.Fbm(d.x * s, d.y * s + i * 5, d.z * s, 3), wz = n3.Fbm(d.x * s, d.y * s, d.z * s + i * 3, 3);
                        float qx = d.x * s * 2 + wx * 2.2f, qy = d.y * s * 2 + wy * 2.2f, qz = d.z * s * 2 + wz * 2.2f;
                        float dens = n.Fbm(qx, qy, qz, 6);
                        float shape = ang + (wx + wy) * .7f;
                        float mask = Mathf.Clamp01(1.05f - shape); mask = mask * mask * (3 - 2 * mask);
                        float body = Mathf.Pow(Mathf.Max(0, dens + .22f) * 1.8f * mask, 1.6f);
                        float halo = Mathf.Exp(-ang * ang * 2.2f) * (.6f + .4f * Mathf.Clamp01(dens + .5f));
                        // bright ionised rims where the density climbs fast
                        float dens2 = n.Fbm(qx + .05f, qy + .05f, qz + .05f, 4);
                        float rim = Mathf.Clamp01((dens - dens2) * 9f) * mask;
                        float fil = Mathf.Pow(Mathf.Clamp01(1 - Mathf.Abs(n3.Fbm(qx * 1.6f, qy * 1.6f, qz * 1.6f, 4)) * 3f), 3) * mask;
                        float hue = Mathf.Clamp01(n2.Fbm(qx * .7f, qy * .7f, qz * .7f, 3) * 2f + .5f);
                        var neb = Color.Lerp(p.A, p.B, hue) * (body * .30f + halo * .035f) + p.Rim * (rim * .10f + fil * .05f) * mask;
                        // dark globules eat the light
                        float glob = Mathf.Clamp01(n3.Fbm(qx * 1.7f + 4, qy * 1.7f, qz * 1.7f, 4) * 3f - .2f) * mask;
                        col = (col + SpriteKit.Saturate(neb, 1.35f) * p.Gain) * (1 - glob * .6f);
                    }

                    // faint large-scale colour so empty space is not flat black
                    float haze = Mathf.Max(0, n.Fbm(d.x * 1.3f + 20, d.y * 1.3f, d.z * 1.3f, 3) + .1f);
                    col += Color.Lerp(P1, P2, Mathf.Clamp01(n2.Fbm(d.x, d.y + 30, d.z, 2) + .5f)) * haze * .006f;
                    col.a = 1;
                    px[y * size + x] = col;
                }
            });
            return faces;
        }

        // Unity cubemap face order: +X, -X, +Y, -Y, +Z, -Z. u,v in -1..1 with v down the image.
        public static Vector3 FaceDir(int f, float u, float v)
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
    }
}
