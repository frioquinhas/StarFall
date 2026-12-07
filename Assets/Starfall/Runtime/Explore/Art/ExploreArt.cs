// Procedural textures, meshes and materials for planet exploration: weathered stone with normal maps,
// planked wood, brass, bone and glowing ether crystal. Cached per planet type so streaming stays cheap.
// If a prefab with the same name exists under Resources/Starfall/Explore/, builders use it instead,
// so hand-made or Blender models can replace any procedural piece without code changes.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Starfall.Explore
{
    public static class ExploreArt
    {
        static readonly Dictionary<string, Material> mats = new();
        static readonly Dictionary<string, Mesh> meshes = new();
        static readonly Dictionary<string, GameObject> prefabs = new();
        static Noise noise;
        static Noise N => noise ??= new Noise(new Rng(0xE7A11u));

        /// <summary>An artist-made replacement for a procedural piece, if one ships in Resources.</summary>
        public static GameObject Prefab(string name)
        {
            if (prefabs.TryGetValue(name, out var go)) return go;
            go = Resources.Load<GameObject>("Starfall/Explore/" + name);
            prefabs[name] = go;
            return go;
        }

        // ---------------- textures ----------------
        static Texture2D Tex(int size, bool srgb, System.Func<float, float, Color> f)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) px[y * size + x] = f(x / (float)size, y / (float)size);
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, !srgb) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            t.SetPixels32(px); t.Apply(true, true);
            return t;
        }

        /// <summary>GLSL-style smoothstep (edge0, edge1, x). Mathf.SmoothStep is a lerp(from, to, t) and was misused here, which flattened cracks, spots and the sun-shaft fade.</summary>
        static float SS(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / (e1 - e0)); return t * t * (3 - 2 * t); }

        // tileable fbm: sample on a torus so u and v wrap
        static float TF(float u, float v, float scale, int oct = 5, float seed = 0)
        {
            float a = u * Mathf.PI * 2, b = v * Mathf.PI * 2, R = scale / (Mathf.PI * 2);
            return N.Fbm(Mathf.Cos(a) * R + seed, Mathf.Sin(a) * R + Mathf.Cos(b) * R, Mathf.Sin(b) * R + seed * .7f, oct);
        }

        static Texture2D NormalFrom(System.Func<float, float, float> h, int size, float strength)
        {
            float e = 1f / size;
            return Tex(size, false, (u, v) =>
            {
                float dx = (h(u + e, v) - h(u - e, v)) * strength, dy = (h(u, v + e) - h(u, v - e)) * strength;
                var n = new Vector3(-dx, -dy, 1).normalized;
                return new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1);
            });
        }

        static Material Build(string key, System.Func<Material> make) { if (!mats.TryGetValue(key, out var m) || !m) { m = make(); mats[key] = m; } return m; }

        static void Normal(Material m, Texture2D nrm, float scale = 1f)
        {
            m.SetTexture("_NormalMap", nrm); m.SetFloat("_NormalScale", scale);
            HDMaterial.ValidateMaterial(m);
        }

        public static Color StoneTint(PlanetType t) => t switch
        {
            PlanetType.Desertico => new Color(.86f, .7f, .52f),
            PlanetType.Gelado => new Color(.72f, .78f, .84f),
            PlanetType.Vulcanico => new Color(.36f, .3f, .3f),
            PlanetType.Exotico => new Color(.78f, .66f, .82f),
            PlanetType.Oceanico => new Color(.78f, .72f, .6f),
            PlanetType.Rochoso => new Color(.55f, .52f, .5f),
            _ => new Color(.8f, .73f, .58f),
        };

        public static Material Stone(PlanetType t) => Build("stone" + t, () =>
        {
            var tint = StoneTint(t);
            float H(float u, float v) { float c = TF(u, v, 6, 5); float crack = Mathf.Abs(TF(u, v, 3, 3, 9)); return c * .7f + SS(0, .025f, crack) * .3f; }
            var alb = Tex(256, true, (u, v) =>
            {
                float n = TF(u, v, 8, 5), crack = Mathf.Abs(TF(u, v, 3, 3, 9)), moss = TF(u, v, 4, 3, 21);
                float grain = TF(u, v, 32, 2, 5);
                var c = tint * (.84f + n * .22f + grain * .06f);                          // soft weathering, fine grain
                c = Color.Lerp(c * .62f, c, SS(0, .022f, crack));          // thin hairline cracks
                if (t is PlanetType.Verdejante or PlanetType.Oceanico) c = Color.Lerp(c, new Color(.28f, .4f, .2f), Mathf.Clamp01(moss * 2.5f - .3f) * .6f);
                if (t == PlanetType.Gelado) c = Color.Lerp(c, Color.white, Mathf.Clamp01(moss * 3f - .2f) * .7f);
                c.a = 1; return c;
            });
            var mask = Tex(128, false, (u, v) => { float n = TF(u, v, 8, 4); return new Color(0, .75f + n * .25f, 0, .18f + n * .12f); });
            var m = Mats.Lit(Color.white, .3f, 0, alb); Mats.SetMask(m, mask); Normal(m, NormalFrom(H, 256, 3f), .35f);
            return m;
        });

        static Texture2D hideNormal;
        /// <summary>Creature hide: the species' colour broken by spots, stripes or mottled scales, over a fine scaly bump.</summary>
        public static Material Hide(Color skin, Color accent, int pattern) => Build($"hide{skin}{accent}{pattern}", () =>
        {
            float seed = (skin.r * 13 + skin.g * 7 + accent.b * 3 + pattern) * 10;
            var alb = Tex(128, true, (u, v) =>
            {
                float n = TF(u, v, 10, 3, seed), k;
                switch (pattern % 3)
                {
                    case 0: k = SS(.18f, .26f, TF(u, v, 14, 2, seed + 5)); break;                                   // leopard spots
                    case 1: k = SS(.35f, .65f, Mathf.Sin(u * Mathf.PI * 2 * 9 + TF(u, v, 4, 2, seed) * 6) * .5f + .5f); break;   // wavy stripes
                    default: k = Mathf.Clamp01(TF(u, v, 22, 2, seed + 9) * 2.5f + .5f); break;                                    // mottled scales
                }
                var c = Color.Lerp(skin, Color.Lerp(skin, accent, .55f) * .8f, k) * (.88f + n * .2f);
                c.a = 1; return c;
            });
            var m = Mats.Lit(Color.white, .32f, 0, alb);
            if (!hideNormal) hideNormal = NormalFrom((u, v) => { float cx = Mathf.Repeat(u * 24, 1) - .5f, cy = Mathf.Repeat(v * 24 + Mathf.Floor(u * 24) * .5f, 1) - .5f; return 1 - Mathf.Sqrt(cx * cx + cy * cy) + TF(u, v, 30, 2) * .3f; }, 128, 1.2f);
            Normal(m, hideNormal, .5f);
            return m;
        });

        // ---------------- foliage cards (stylized painterly leaves, alpha-clipped, double-sided) ----------------
        public enum Leaf { Cluster, Needles, Frond, Flower }

        /// <summary>Leaf-card material: a painted cluster of leaves on a transparent card, tinted. Lit from outward crown normals.</summary>
        public static Material Foliage(Color tint, Leaf style, Color? flower = null) => Build($"foliage{tint}{style}{flower}", () =>
        {
            var fc = flower ?? new Color(1f, .45f, .6f);
            var r = new Rng((uint)style * 977 + 3);
            Texture2D tex;
            switch (style)
            {
                case Leaf.Needles:
                {
                    // a drooping pine bough: a stem down the middle, dense needles slanting outward
                    tex = Tex(128, true, (u, v) =>
                    {
                        float x = u - .5f, edge = (1 - v) * .42f + .04f;
                        if (Mathf.Abs(x) > edge || v < .02f) return new Color(0, 0, 0, 0);
                        float slant = Mathf.Repeat(v * 22 + Mathf.Abs(x) * 9, 1);
                        bool needle = slant < .42f || Mathf.Abs(x) < .025f;
                        float shade = .62f + v * .35f + (Mathf.Abs(x) / Mathf.Max(edge, .01f)) * .18f;
                        return needle ? new Color(shade * .92f, shade, shade * .85f, 1) : new Color(0, 0, 0, 0);
                    });
                    break;
                }
                case Leaf.Frond:
                {
                    // fern frond: rib up the middle, paired leaflets shrinking toward the tip
                    tex = Tex(128, true, (u, v) =>
                    {
                        float x = Mathf.Abs(u - .5f), width = Mathf.Sin(Mathf.Clamp01(v) * Mathf.PI) * .46f * (1 - v * .45f);
                        float seg = Mathf.Repeat(v * 14, 1);
                        bool leaflet = x < width * (1 - Mathf.Abs(seg - .5f) * 1.2f) && v > .04f;
                        bool rib = x < .018f && v < .97f;
                        if (!leaflet && !rib) return new Color(0, 0, 0, 0);
                        float shade = .6f + v * .3f + (rib ? -.15f : x * .5f);
                        return new Color(shade * .9f, shade, shade * .8f, 1);
                    });
                    break;
                }
                case Leaf.Flower:
                {
                    // three blossoms: five round petals and a golden heart
                    var centres = new[] { new Vector2(.3f, .32f), new Vector2(.68f, .4f), new Vector2(.47f, .72f) };
                    tex = Tex(128, true, (u, v) =>
                    {
                        foreach (var c in centres)
                        {
                            var d = new Vector2(u, v) - c; float rr = d.magnitude, a = Mathf.Atan2(d.y, d.x);
                            float petal = .17f * (.72f + .28f * Mathf.Abs(Mathf.Cos(a * 2.5f)));
                            if (rr < .045f) return new Color(1f, .82f, .25f, 1);
                            if (rr < petal) { float k = rr / petal; var col = Color.Lerp(Color.white, fc, .35f + k * .65f); col.a = 1; return col; }
                        }
                        return new Color(0, 0, 0, 0);
                    });
                    break;
                }
                default:
                {
                    // broadleaf cluster: a dozen overlapping pointed leaves, lighter toward the top, a darker vein
                    int n = 13; var pos = new Vector2[n]; var ang = new float[n]; var len = new float[n]; var tone = new float[n];
                    for (int i = 0; i < n; i++)
                    {
                        float a = r.Range(0, Mathf.PI * 2), d = Mathf.Sqrt(r.Next()) * .26f;
                        pos[i] = new Vector2(.5f + Mathf.Cos(a) * d, .5f + Mathf.Sin(a) * d);
                        ang[i] = a + r.Range(-.6f, .6f); len[i] = r.Range(.14f, .22f); tone[i] = r.Range(.75f, 1.1f);
                    }
                    tex = Tex(128, true, (u, v) =>
                    {
                        var px = new Vector2(u, v); int hit = -1; float along = 0;
                        for (int i = n - 1; i >= 0 && hit < 0; i--)
                        {
                            var d = px - pos[i]; var dir = new Vector2(Mathf.Cos(ang[i]), Mathf.Sin(ang[i]));
                            float t = Vector2.Dot(d, dir) / len[i], w = Mathf.Abs(d.x * -dir.y + d.y * dir.x) / len[i];
                            if (t > -1 && t < 1 && w < .42f * (1 - t * t)) { hit = i; along = t; }
                        }
                        if (hit < 0) return new Color(0, 0, 0, 0);
                        var dd = px - pos[hit]; var dr = new Vector2(Mathf.Cos(ang[hit]), Mathf.Sin(ang[hit]));
                        float vein = Mathf.Abs(dd.x * -dr.y + dd.y * dr.x) / len[hit];
                        float shade = tone[hit] * (.7f + v * .38f) * (vein < .04f ? .85f : 1f) * (.92f + along * .08f);
                        return new Color(shade * .95f, shade, shade * .85f, 1);
                    });
                    break;
                }
            }
            tex.wrapMode = TextureWrapMode.Clamp;   // cards: no bleed from the opposite edge
            var m = Mats.Lit(style == Leaf.Flower ? Color.white : tint, .12f, 0, tex);
            m.SetFloat("_AlphaCutoffEnable", 1); m.SetFloat("_AlphaCutoff", .38f);   // low cutoff keeps far mips from thinning out
            m.SetFloat("_DoubleSidedEnable", 1); m.SetFloat("_DoubleSidedNormalMode", 2);   // same (outward) normal on both faces
            m.SetFloat("_CullMode", 0); m.SetFloat("_CullModeForward", 0);
            m.EnableKeyword("_ALPHATEST_ON"); m.EnableKeyword("_DOUBLESIDED_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            HDMaterial.ValidateMaterial(m);
            m.enableInstancing = true;
            return m;
        });

        /// <summary>Stylized warm bark: vertical fibres and furrows with a soft bump, a faint self-light so trunks never go black in crown shade.</summary>
        public static Material Bark(Color tint) => Build($"bark{tint}", () =>
        {
            float H(float u, float v) { float fib = TF(u * 3, v, 10, 3); float furrow = Mathf.Abs(Mathf.Sin((u * 8 + TF(u, v, 3, 2, 4) * 2) * Mathf.PI)); return fib * .5f + SS(.0f, .5f, furrow) * .5f; }
            var alb = Tex(256, true, (u, v) =>
            {
                float h = H(u, v), moss = Mathf.Clamp01(TF(u, v, 5, 3, 31) * 2.2f - .4f);
                var c = tint * (.62f + h * .55f);
                c = Color.Lerp(c, new Color(.32f, .42f, .18f), moss * .35f);
                c.a = 1; return c;
            });
            var m = Mats.Lit(Color.white, .1f, 0, alb);   // no normal map: on these generated tubes it turned the bark violet-black
            Mats.SetEmissive(m, tint * .08f);
            m.enableInstancing = true;
            return m;
        });

        /// <summary>Additive sun-shaft card: soft across, fading at both ends, with faint dust streaks.</summary>
        public static Material Shaft() => Build("shaft", () =>
        {
            var tex = Tex(64, true, (u, v) =>
            {
                float across = Mathf.Pow(Mathf.Sin(u * Mathf.PI), 1.6f), ends = SS(0, .12f, v) * (1 - SS(.3f, .92f, v));   // brightest near the ground, dissolving up into the crowns
                float streak = .75f + .25f * Mathf.Sin(u * 37 + Mathf.Sin(u * 11) * 3);
                float k = across * ends * streak; return new Color(k, k, k, k);
            });
            tex.wrapMode = TextureWrapMode.Clamp;
            var m = Mats.Glow(new Color(1f, .86f, .6f) * .1f, tex); m.enableInstancing = true; return m;
        });

        public static Material Wood() => Build("wood", () =>
        {
            float H(float u, float v) { float plank = Mathf.Repeat(v * 6, 1); float seam = SS(0, .04f, plank) * SS(1, .96f, plank); return seam * .7f + TF(u * 4, v, 10, 3) * .3f; }
            var alb = Tex(256, true, (u, v) =>
            {
                float plank = Mathf.Floor(v * 6), grain = Mathf.Sin((u * 40 + TF(u, v, 6, 3) * 8) + plank * 7) * .5f + .5f;
                var c = Color.Lerp(new Color(.32f, .19f, .1f), new Color(.52f, .33f, .18f), grain * .6f + (plank % 2) * .15f);
                float pv = Mathf.Repeat(v * 6, 1); if (pv < .04f || pv > .96f) c *= .45f;
                c.a = 1; return c;
            });
            var m = Mats.Lit(Color.white, .22f, 0, alb); Normal(m, NormalFrom(H, 256, 3f));
            return m;
        });

        public static Material Brass() => Build("brass", () =>
        {
            var alb = Tex(128, true, (u, v) => { float n = TF(u, v, 10, 4); var c = Color.Lerp(new Color(.55f, .38f, .16f), new Color(.92f, .7f, .34f), .55f + n * .5f); c.a = 1; return c; });
            var mask = Tex(128, false, (u, v) => { float n = TF(u, v, 10, 4, 3); return new Color(1, 1, 0, .55f + n * .3f); });
            var m = Mats.Lit(Color.white, .6f, 1, alb); Mats.SetMask(m, mask);
            return m;
        });

        public static Material Metal(Color c, float rust) => Build($"metal{c}{rust}", () =>
        {
            // corrugated painted tin: rust gathers in patches and runs down in streaks; bare metal shows where paint chipped
            float Rust(float u, float v)
            {
                float patch = TF(u, v, 5, 3, 13) * 2.2f + rust - .55f;
                float streak = TF(u * 6, v * .7f, 6, 2, 31) * 1.6f + rust - .7f;   // tall, thin runs
                return SS(0, 1, Mathf.Clamp01(Mathf.Max(patch, streak) * 2.5f));
            }
            var alb = Tex(128, true, (u, v) =>
            {
                float n = TF(u, v, 10, 3), r = Rust(u, v), chip = SS(.32f, .38f, TF(u, v, 18, 2, 7));
                var paint = c * (.9f + n * .18f);
                var col = Color.Lerp(paint, new Color(.55f, .55f, .56f), chip * .6f);
                col = Color.Lerp(col, Color.Lerp(new Color(.42f, .2f, .09f), new Color(.6f, .32f, .14f), n + .5f), r);
                col.a = 1; return col;
            });
            var mask = Tex(128, false, (u, v) => { float r = Rust(u, v), chip = SS(.32f, .38f, TF(u, v, 18, 2, 7)); return new Color(Mathf.Clamp01(chip * .9f + .1f) * (1 - r), 1, 0, .38f - r * .3f); });
            var m = Mats.Lit(Color.white, .35f, 1, alb); Mats.SetMask(m, mask);
            Normal(m, NormalFrom((u, v) => Mathf.Sin(u * Mathf.PI * 2 * 16) * .5f + TF(u, v, 20, 2) * .15f, 128, 2.5f), .6f);
            return m;
        });

        public static Material Bone() => Build("bone", () =>
        {
            float H(float u, float v) => TF(u, v, 12, 5);
            var alb = Tex(128, true, (u, v) => { float n = TF(u, v, 12, 5); var c = Color.Lerp(new Color(.72f, .66f, .52f), new Color(.95f, .92f, .82f), .6f + n * .5f); c.a = 1; return c; });
            var m = Mats.Lit(Color.white, .35f, 0, alb); Normal(m, NormalFrom(H, 128, 3f));
            return m;
        });

        public static Material Dirt(PlanetType t) => Build("dirt" + t, () =>
        {
            var tint = StoneTint(t) * .6f;
            var alb = Tex(128, true, (u, v) => { float n = TF(u, v, 14, 5); var c = tint * (.7f + n * .5f); c.a = 1; return c; });
            return Mats.Lit(Color.white, .08f, 0, alb);
        });

        public static Material Cloth(Color c) => Build($"cloth{c}", () =>
        {
            var m = Mats.Lit(Color.white, .15f, 0, TextureGen.Sail(c, new Color(.1f, .08f, .06f)));
            m.SetFloat("_DoubleSidedEnable", 1); HDMaterial.ValidateMaterial(m);
            return m;
        });

        public static Material Plain(Color c, float smooth = .3f, float metal = 0) => Build($"plain{c}{smooth}{metal}", () => Mats.Lit(c, smooth, metal));

        /// <summary>Lit surface that also glows: crystals, glyphs, eggs, lanterns.</summary>
        public static Material Glowing(Color baseCol, Color glow, float power) => Build($"glow{baseCol}{glow}{power}", () =>
        {
            var m = Mats.Lit(baseCol, .85f, 0); Mats.SetEmissive(m, glow * power); return m;
        });

        public static Material Additive(Color hdr) => Build($"add{hdr}", () => Mats.Glow(hdr, TextureGen.Radial(new Color(1, 1, 1, 1), new Color(1, 1, 1, .35f), .25f)));

        public static Material Glyphs(Color glow) => Build($"glyphs{glow}", () =>
        {
            var r = new Rng(77);
            var cells = new bool[16 * 32]; for (int i = 0; i < cells.Length; i++) cells[i] = r.Chance(.35f);
            var em = Tex(128, true, (u, v) =>
            {
                int cx = (int)(u * 16), cy = (int)(v * 32); float fx = u * 16 - cx, fy = v * 32 - cy;
                bool on = cells[(cy % 32) * 16 + cx % 16] && fx > .15f && fx < .85f && fy > .2f && fy < .8f && (cx % 4 != 3);
                return on ? Color.white : Color.black;
            });
            var m = Stone(PlanetType.Rochoso);
            var mm = new Material(m); Mats.SetEmissive(mm, glow * 2.2f, em);
            return mm;
        });

        // ---------------- meshes ----------------
        static Mesh Cached(string key, System.Func<Mesh> make) { if (!meshes.TryGetValue(key, out var m) || !m) { m = make(); meshes[key] = m; } return m; }

        /// <summary>Noise-displaced rock of unit size; variant picks one of several shapes.</summary>
        public static Mesh Rock(int variant, float rough = .35f) => Cached($"rock{variant}{rough}", () =>
        {
            var m = MeshGen.Sphere(.5f, 22, 14); var v = m.vertices; var nz = new Noise(new Rng((uint)(variant * 7919 + 3)));
            for (int i = 0; i < v.Length; i++)
            {
                var d = v[i].normalized;
                float k = 1 + nz.Fbm(d.x * 1.6f + variant, d.y * 1.6f, d.z * 1.6f, 4) * rough * 2;
                float flat = d.y < -.3f ? Mathf.Lerp(1, .55f, (-.3f - d.y) / .7f) : 1;   // flat bottoms sit on the ground
                v[i] = new Vector3(d.x * k, d.y * k * flat, d.z * k) * .5f;
            }
            m.vertices = v; m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        });

        /// <summary>A chipped, bevelled block of unit size (centre at the base).</summary>
        public static Mesh Block(int variant, float chip = .06f) => Cached($"block{variant}{chip}", () =>
        {
            var m = MeshGen.Sphere(1, 24, 16); var v = m.vertices; var uv = new Vector2[v.Length]; var nz = new Noise(new Rng((uint)(variant * 131 + 11)));
            for (int i = 0; i < v.Length; i++)
            {
                var d = v[i].normalized;
                float mx = Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y), Mathf.Abs(d.z));
                var cube = d / mx; var p = Vector3.Lerp(cube, d, .12f);   // slightly rounded edges
                float c = nz.Fbm(p.x * 3 + variant, p.y * 3, p.z * 3, 3) * chip;
                p *= 1 + c;
                v[i] = new Vector3(p.x * .5f, p.y * .5f + .5f, p.z * .5f);
                // box-projected UVs: the sphere's own UVs pinch and streak on a squared block
                float ax = Mathf.Abs(d.x), ay = Mathf.Abs(d.y), az = Mathf.Abs(d.z);
                uv[i] = ax >= ay && ax >= az ? new Vector2(p.z, p.y) : ay >= az ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y);
            }
            m.uv = uv;
            m.vertices = v; m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        });

        /// <summary>Fluted column, height 1, radius .5, base at 0. broken jags the top.</summary>
        public static Mesh Column(bool broken, int variant) => Cached($"col{broken}{variant}", () =>
        {
            var b = new MeshBuilder(); var r = new Rng((uint)variant + 5);
            const int seg = 32, rows = 12;
            var jag = new float[seg + 1]; for (int i = 0; i <= seg; i++) jag[i] = broken ? r.Range(.75f, 1f) : 1f; jag[seg] = jag[0];
            b.Grid(seg, rows, (u, v) =>
            {
                float a = u * Mathf.PI * 2, flute = 1 - .06f * Mathf.Pow(Mathf.Abs(Mathf.Sin(a * 8)), .5f);
                float taper = 1 - v * .12f, h = v * jag[Mathf.RoundToInt(u * seg)];
                return new Vector3(Mathf.Cos(a) * .5f * flute * taper, h, Mathf.Sin(a) * .5f * flute * taper);
            }, (u, v) => new Vector2(u * 3, v * 4));
            return b.ToMesh("column", true);
        });

        /// <summary>Half dome open toward -Z, unit radius, base at 0. Seen from inside and outside.</summary>
        public static Mesh Shell(int variant) => Cached($"shell{variant}", () =>
        {
            var b = new MeshBuilder(); var nz = new Noise(new Rng((uint)variant + 99));
            b.Grid(40, 18, (u, v) =>
            {
                float th = Mathf.Lerp(-.25f, Mathf.PI + .25f, u), ph = v * Mathf.PI * .5f;
                var d = new Vector3(Mathf.Cos(th) * Mathf.Cos(ph), Mathf.Sin(ph), Mathf.Sin(th) * Mathf.Cos(ph));
                float k = 1 + nz.Fbm(d.x * 2, d.y * 2, d.z * 2, 4) * .35f;
                return d * k;
            }, (u, v) => new Vector2(u * 6, v * 3));
            // close the back to make it a cave: far wall is the arc itself (open front faces -Z)
            return b.ToMesh("shell", true);
        });

        public static Mesh HullPiece(int variant) => Cached($"hull{variant}", () =>
        {
            // a broken half-barrel of planks: x across, z along, open at both ends, jagged rim
            var b = new MeshBuilder(); var r = new Rng((uint)variant * 17 + 1);
            var rim = new float[25]; for (int i = 0; i < rim.Length; i++) rim[i] = r.Range(.82f, 1f);
            b.Grid(24, 10, (u, v) =>
            {
                float a = Mathf.Lerp(Mathf.PI * .05f, Mathf.PI * .95f, u);
                float len = v * rim[Mathf.RoundToInt(u * 24)];
                float belly = 1 - Mathf.Pow(len * 2 - 1, 2) * .25f;
                return new Vector3(Mathf.Cos(a) * .5f * belly, -Mathf.Sin(a) * .5f * belly + .5f, len - .5f);
            }, (u, v) => new Vector2(v * 2, u * 2));
            return b.ToMesh("hull", true);
        });

        /// <summary>Open-sided hide tent: a sagging cone of unit size with a door gap toward -Z.</summary>
        public static Mesh Tent() => Cached("tent", () =>
        {
            var b = new MeshBuilder();
            b.Grid(24, 6, (u, v) =>
            {
                float a = Mathf.Lerp(-Mathf.PI * .5f + .45f, Mathf.PI * 1.5f - .45f, u);
                float rr = (1 - v) * .5f * (1 + Mathf.Sin(u * 50) * .02f), sag = Mathf.Sin(v * Mathf.PI) * .06f;
                return new Vector3(Mathf.Cos(a) * (rr - sag), v, Mathf.Sin(a) * (rr - sag));
            }, (u, v) => new Vector2(u * 3, v * 2));
            int count = b.V.Count, tris = b.I.Count;
            for (int k = 0; k < count; k++) { b.V.Add(b.V[k]); b.UV.Add(b.UV[k]); }
            for (int k = 0; k < tris; k += 3) { b.I.Add(b.I[k] + count); b.I.Add(b.I[k + 2] + count); b.I.Add(b.I[k + 1] + count); }
            return b.ToMesh("tent", true);
        });

        public static Mesh Crystal() => Cached("crystal", () => MeshGen.Cylinder(.02f, .5f, 1f, 6));
        public static Mesh Sphere() => Cached("sph", () => MeshGen.Sphere(.5f, 24, 16));
        public static Mesh Cyl() => Cached("cyl", () => MeshGen.Cylinder(.5f, .5f, 1f, 16));
        public static Mesh Box() => Cached("box", () => MeshGen.Box(Vector3.one));
        public static Mesh Arc(float arc) => Cached($"arc{arc}", () => MeshGen.TorusArc(1f, .12f, 10, 28, arc));
        public static Mesh Sail() => Cached("sail", () => MeshGen.Sail(1, 1, .15f));
        public static Mesh Quad() => Cached("quad", () => MeshGen.Quad(1));

        // ---------------- helpers ----------------
        public static Transform Part(Transform parent, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3 scale, bool shadows = true)
        {
            var go = new GameObject(mesh ? mesh.name : "parte"); var t = go.transform; t.SetParent(parent, false);
            t.localPosition = pos; t.localRotation = rot; t.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return t;
        }

        public static Light PointLight(Transform parent, Vector3 pos, Color c, float lumen, float range)
        {
            var go = new GameObject("Luz"); go.transform.SetParent(parent, false); go.transform.localPosition = pos;
            var l = go.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = range; l.intensity = lumen; l.shadows = LightShadows.None;
            if (!go.TryGetComponent<HDAdditionalLightData>(out _)) go.AddComponent<HDAdditionalLightData>();
            return l;
        }

        public static Transform Glint(Transform parent, Vector3 pos, Color c, float size)
        {
            var t = Part(parent, Quad(), Additive(c), pos, Quaternion.identity, Vector3.one * size, false);
            t.gameObject.AddComponent<Billboard>();
            return t;
        }
    }

    /// <summary>Turns a quad to face the camera and gently pulses it.</summary>
    public sealed class Billboard : MonoBehaviour
    {
        public float Pulse = .25f; Vector3 baseScale; float phase;
        void Awake() { baseScale = transform.localScale; phase = Random.value * 6.28f; }
        void LateUpdate()
        {
            var cam = Camera.main; if (!cam) return;
            transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, cam.transform.up);
            transform.localScale = baseScale * (1 + Mathf.Sin(Time.time * 3 + phase) * Pulse);
        }
    }

    /// <summary>Lantern and campfire flicker.</summary>
    public sealed class Flicker : MonoBehaviour
    {
        Light l; float baseI, seed;
        void Awake() { l = GetComponent<Light>(); baseI = l ? l.intensity : 0; seed = Random.value * 100; }
        void Update() { if (l) l.intensity = baseI * (.82f + Mathf.PerlinNoise(seed, Time.time * 6) * .36f); }
    }
}
