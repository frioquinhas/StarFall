// Helpers for the Starfall/SpaceSprite shader: build sprite meshes, make materials, paint procedural textures.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using UnityEngine;
using UnityEngine.Rendering;

namespace Starfall.Flight
{
    public struct SpriteDef
    {
        public Vector3 Pos; public float Size; public Color Color; public float Rotation, Twinkle, Streak;
        public int Cell;   // atlas cell (0..3 in a 2x2 atlas), or -1 for the whole texture
    }

    public static class SpriteKit
    {
        static Shader shader; static bool looked;
        public static bool Available { get { if (!looked) { looked = true; shader = Shader.Find("Starfall/SpaceSprite"); if (shader == null || !shader.isSupported) { shader = null; Debug.LogWarning("[Starfall] Shader Starfall/SpaceSprite em falta: efeitos espaciais desligados."); } } return shader != null; } }

        public static Material Material(Texture tex, Color tint, float intensity = 1, float absorb = 0)
        {
            if (!Available) return null;
            var m = new Material(shader) { renderQueue = 3000 };
            if (tex) m.SetTexture("_MainTex", tex);
            m.SetColor("_Tint", tint); m.SetFloat("_Intensity", intensity); m.SetFloat("_Absorb", absorb);
            return m;
        }
        public static void Fade(Material m, float nearStart, float nearEnd, float farStart = 0, float farEnd = 0) { if (m) m.SetVector("_Fade", new Vector4(nearStart, nearEnd, farStart, farEnd)); }

        static readonly Vector2[] Corners = { new(-1, -1), new(1, -1), new(1, 1), new(-1, 1) };

        public static Mesh Build(IList<SpriteDef> s, Mesh into = null, float boundsRadius = 1e7f)
        {
            int n = s.Count;
            var pos = new Vector3[n * 4]; var col = new Color[n * 4]; var uv = new Vector4[n * 4]; var cr = new Vector4[n * 4]; var idx = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                var sp = s[i];
                Vector2 o = Vector2.zero, sz = Vector2.one;
                if (sp.Cell >= 0) { o = new Vector2((sp.Cell & 1) * .5f, (sp.Cell >> 1 & 1) * .5f); sz = new Vector2(.5f, .5f); }
                for (int c = 0; c < 4; c++)
                {
                    int v = i * 4 + c; var k = Corners[c];
                    pos[v] = sp.Pos; col[v] = sp.Color;
                    uv[v] = new Vector4(o.x + (k.x * .5f + .5f) * sz.x, o.y + (k.y * .5f + .5f) * sz.y, sp.Rotation, sp.Twinkle);
                    cr[v] = new Vector4(k.x, k.y, sp.Size, sp.Streak);
                }
                idx[i * 6] = i * 4; idx[i * 6 + 1] = i * 4 + 1; idx[i * 6 + 2] = i * 4 + 2;
                idx[i * 6 + 3] = i * 4; idx[i * 6 + 4] = i * 4 + 2; idx[i * 6 + 5] = i * 4 + 3;
            }
            var m = into ? into : new Mesh();
            if (into) m.Clear();
            m.indexFormat = n * 4 > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            m.vertices = pos; m.colors = col; m.SetUVs(0, uv); m.SetUVs(1, cr); m.triangles = idx;
            m.bounds = new Bounds(Vector3.zero, Vector3.one * boundsRadius * 2);
            return m;
        }

        public static MeshRenderer Renderer(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return r;
        }

        /// <summary>Push a colour away from grey (k > 1 = more saturated), keeping its brightness.</summary>
        public static Color Saturate(Color c, float k)
        {
            float l = c.r * .2126f + c.g * .7152f + c.b * .0722f;
            return new Color(Mathf.Max(0, l + (c.r - l) * k), Mathf.Max(0, l + (c.g - l) * k), Mathf.Max(0, l + (c.b - l) * k), c.a);
        }

        /// <summary>Glow that peaks at radius `inner` (as a fraction of the sprite) and falls off outward with the given width; flat inside.</summary>
        public static Texture2D Halo(float inner, float width, int size = 256)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size * 2 - 1, v = (y + .5f) / size * 2 - 1, d = Mathf.Sqrt(u * u + v * v);
                    float t = Mathf.Max(0, d - inner);
                    float val = Mathf.Exp(-t / Mathf.Max(.01f, width)) * Mathf.Pow(Mathf.Clamp01(1 - d), 1.5f) / Mathf.Pow(Mathf.Clamp01(1 - inner) + 1e-3f, 1.5f);
                    px[y * size + x] = Gray(Mathf.Clamp01(val), 0);
                }
            return Upload(px, size);
        }

        /// <summary>Soft eclipse-like corona: many faint tapering streamers around a hole the size of the star.</summary>
        public static Texture2D Corona(Rng r, int size = 512, float hole = .3f)
        {
            const int count = 48;
            var len = new float[count]; var wid = new float[count]; var gain = new float[count];
            var off = new float[count];
            for (int i = 0; i < count; i++) { len[i] = r.Range(.25f, 1f); wid[i] = r.Range(.08f, .5f); gain[i] = .15f + .85f * Mathf.Pow(r.Next(), 2.5f); off[i] = r.Range(-.35f, .35f); }
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size * 2 - 1, v = (y + .5f) / size * 2 - 1, d = Mathf.Sqrt(u * u + v * v);
                    float a = (Mathf.Atan2(v, u) / (Mathf.PI * 2) + .5f) * count;
                    int i0 = Mathf.FloorToInt(a) % count, i1 = (i0 + 1) % count; float f = a - Mathf.Floor(a);
                    float t = (d - hole) / (1 - hole); if (t <= 0) t = 0;   // inside the disc: hidden by the star anyway, but no hard edge at the limb
                    float f0 = f - off[i0], f1 = 1 - f + off[i1];   // streamers sit off-centre in their slots, so the spacing is irregular
                    float s0 = Mathf.Exp(-(f0 * f0) / (wid[i0] * .2f)) * gain[i0] * Mathf.Clamp01(1 - t / len[i0]);
                    float s1 = Mathf.Exp(-(f1 * f1) / (wid[i1] * .2f)) * gain[i1] * Mathf.Clamp01(1 - t / len[i1]);
                    float val = (s0 + s1) * Mathf.Pow(1 - Mathf.Clamp01(t), 2) * .8f + Mathf.Exp(-t * 6f) * .5f;
                    px[y * size + x] = Gray(val, 0);
                }
            return Upload(px, size);
        }

        // ---------------- procedural textures (premultiplied, white; tint comes from vertex colour) ----------------
        static Texture2D Upload(Color32[] px, int size) => TextureGen.Upload(px, size, size, true, TextureWrapMode.Clamp);
        static Color32 Gray(float v, float a) { byte b = (byte)(Mathf.Clamp01(v) * 255), c = (byte)(Mathf.Clamp01(a) * 255); return new Color32(b, b, b, c); }

        /// <summary>Soft star: tight core, gentle halo, faint four-point glint.</summary>
        public static Texture2D Star(int size = 64)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size * 2 - 1, v = (y + .5f) / size * 2 - 1, d = Mathf.Sqrt(u * u + v * v);
                    float edge = Mathf.Clamp01(1 - d);
                    float val = Mathf.Exp(-d * d * 30f) + .3f * Mathf.Exp(-d * 6f) * edge + .25f * (Mathf.Exp(-Mathf.Abs(u) * 50f) + Mathf.Exp(-Mathf.Abs(v) * 50f)) * edge * edge;
                    px[y * size + x] = Gray(val, val * .5f);
                }
            return Upload(px, size);
        }

        /// <summary>Speed streak: bright thin core along v, soft ends.</summary>
        public static Texture2D Streak(int size = 64)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size * 2 - 1, v = (y + .5f) / size * 2 - 1;
                    float across = Mathf.Exp(-u * u * 12f), along = Mathf.Clamp01(1 - Mathf.Abs(v)); along = Mathf.Pow(along, .7f) * (v > 0 ? 1 : .6f + .4f * along);
                    float val = across * along;
                    px[y * size + x] = Gray(val, 0);
                }
            return Upload(px, size);
        }

        /// <summary>2x2 atlas of billowing cloud puffs, each a different shape.</summary>
        public static Texture2D CloudAtlas(string seed, int size = 512)
        {
            var px = new Color32[size * size]; int half = size / 2;
            for (int cell = 0; cell < 4; cell++)
            {
                var n = new Noise(Rng.Stream(seed, "puff" + cell));
                int ox = (cell & 1) * half, oy = (cell >> 1) * half;
                for (int y = 0; y < half; y++)
                    for (int x = 0; x < half; x++)
                    {
                        float u = (x + .5f) / half * 2 - 1, v = (y + .5f) / half * 2 - 1;
                        float w = n.Fbm(u * 1.4f + 7, v * 1.4f, cell * 3.1f, 3);
                        float d = Mathf.Sqrt(u * u + v * v) + w * .45f;
                        float fall = Mathf.Clamp01(1.05f - d); fall = fall * fall * (3 - 2 * fall);
                        float body = Mathf.Max(0, n.Fbm(u * 2.6f + w * 1.5f, v * 2.6f - w, 1.7f + cell, 5) + .3f) * 1.5f;
                        float wisp = Mathf.Pow(Mathf.Max(0, 1 - Mathf.Abs(n.Fbm(u * 4 + 3, v * 4, w * 2, 4)) * 3.5f), 3) * .5f;
                        float val = Mathf.Clamp01((body + wisp) * fall);
                        px[(oy + y) * size + ox + x] = Gray(val, val);
                    }
            }
            return Upload(px, size);
        }

        /// <summary>Spiral galaxy seen at an angle: warm core, star-flecked arms, dust lanes.</summary>
        public static Texture2D Galaxy(Rng r, int size = 256)
        {
            var px = new Color32[size * size]; var n = new Noise(r);
            int arms = r.Int(2, 4); float twist = r.Range(2.5f, 4.5f), tilt = r.Range(.35f, 1f);
            var core = new Color(1f, .85f, .6f); var arm = Color.Lerp(new Color(.6f, .7f, 1f), new Color(1f, .6f, .85f), r.Next());
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size * 2 - 1, v = ((y + .5f) / size * 2 - 1) / tilt;
                    float d = Mathf.Sqrt(u * u + v * v), a = Mathf.Atan2(v, u);
                    float spiral = Mathf.Cos(arms * (a - twist * Mathf.Log(d + .05f)));
                    float armK = Mathf.Pow(Mathf.Clamp01(spiral * .5f + .5f), 3) * Mathf.Exp(-d * 2.8f);
                    float fleck = n.Sample(u * 60, v * 60, 0) > .55f ? .6f : 0;
                    float lane = Mathf.Clamp01(1 - Mathf.Pow(Mathf.Clamp01(-spiral * .5f + .6f), 6) * .6f);
                    float coreK = Mathf.Exp(-d * d * 40f) * 1.2f + Mathf.Exp(-d * 9f) * .4f;
                    var c = core * coreK + arm * (armK * (1 + fleck) * lane);
                    float edge = Mathf.Clamp01((1 - d) * 3);
                    c *= edge; float a2 = Mathf.Clamp01(c.maxColorComponent);
                    px[y * size + x] = new Color32((byte)(Mathf.Clamp01(c.r) * 255), (byte)(Mathf.Clamp01(c.g) * 255), (byte)(Mathf.Clamp01(c.b) * 255), (byte)(a2 * 120));
                }
            return Upload(px, size);
        }

        /// <summary>A forked lightning bolt drawn top to bottom with a glow.</summary>
        public static Texture2D Bolt(Rng r, int size = 256)
        {
            var val = new float[size * size];
            void Seg(Vector2 a, Vector2 b, float w, int depth)
            {
                if (depth == 0)
                {
                    int steps = Mathf.CeilToInt(Vector2.Distance(a, b) * size);
                    for (int i = 0; i <= steps; i++)
                    {
                        var p = Vector2.Lerp(a, b, i / (float)Mathf.Max(1, steps)) * size;
                        int rad = Mathf.CeilToInt(w * 6);
                        for (int dy = -rad; dy <= rad; dy++)
                            for (int dx = -rad; dx <= rad; dx++)
                            {
                                int X = (int)p.x + dx, Y = (int)p.y + dy; if (X < 0 || Y < 0 || X >= size || Y >= size) continue;
                                float dd = Mathf.Sqrt(dx * dx + dy * dy);
                                val[Y * size + X] = Mathf.Max(val[Y * size + X], Mathf.Exp(-dd * dd / (w * w * .8f)) + .25f * Mathf.Exp(-dd / (w * 3)));
                            }
                    }
                    return;
                }
                var mid = (a + b) * .5f + Vector2.Perpendicular(b - a) * r.Range(-.25f, .25f);
                Seg(a, mid, w, depth - 1); Seg(mid, b, w, depth - 1);
                if (depth >= 3 && r.Chance(.35f)) { var end = mid + (b - a).normalized * r.Range(.1f, .3f) + Vector2.Perpendicular(b - a).normalized * r.Range(-.25f, .25f); Seg(mid, end, w * .6f, depth - 2); }
            }
            Seg(new Vector2(.5f + r.Range(-.1f, .1f), .97f), new Vector2(.5f + r.Range(-.2f, .2f), .03f), 1.6f, 6);
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++) { float edge = 1; px[i] = Gray(val[i] * edge, val[i] * .3f); }
            return Upload(px, size);
        }
    }
}
