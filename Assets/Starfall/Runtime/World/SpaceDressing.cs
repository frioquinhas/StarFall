// Things that make open space feel deep and alive, on top of the painted sky cubemap:
//  - huge soft nebula banks floating far out in the system (parallax as you fly), tinted in the system palette;
//  - bright stars that twinkle, on a far sphere that follows the camera;
//  - long rays around the central star;
//  - fine dust motes drifting around the camera, so speed reads even in empty space.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using UnityEngine;

namespace Starfall.World
{
    public sealed class SpaceDressing : MonoBehaviour
    {
        readonly List<(Transform t, float size)> banks = new();
        readonly List<Transform> stars = new();
        readonly List<Material> starGroups = new();
        readonly List<float> groupPhase = new();
        readonly List<Color> groupColor = new();
        readonly List<Transform> motes = new();
        Transform rays; float raysSize; Material raysMat; Color raysColor;
        Vector3[] starDirs; float[] starScale;
        const float StarSphere = 1.5e6f, MoteBox = 160f;

        public static SpaceDressing Build(StarSystem sys, Transform root, float starRadius)
        {
            var go = new GameObject("Ambiente espacial"); go.transform.SetParent(root, false);
            var d = go.AddComponent<SpaceDressing>();
            d.Make(sys, starRadius);
            return d;
        }

        static Transform Quad(Transform parent, string name, Material mat)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = QuadMesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }
        static Mesh quad; static Mesh QuadMesh => quad ? quad : quad = MeshGen.Quad(1);

        void Make(StarSystem sys, float starR)
        {
            var r = Rng.Stream(sys.Seed, "dressing");
            var A = sys.NebulaPalette[0]; var B = sys.NebulaPalette[1]; var C = sys.NebulaPalette[2];
            float WS = Config.WorldScale;
            float outer = 0; foreach (var p in sys.Planets) outer = Mathf.Max(outer, p.Orbit); outer *= WS;

            // nebula banks: a few cloud textures reused at many sizes and tints
            var tex = new Texture2D[4];
            for (int i = 0; i < tex.Length; i++) tex[i] = CloudTexture(new Noise(Rng.Stream(sys.Seed, "bank" + i)), 256);
            var band = sys.NebulaBand;
            for (int i = 0; i < 46; i++)
            {
                // mostly in a thick sheet perpendicular to the band direction, beyond the outer planets
                var dir = new Vector3(r.Range(-1, 1), r.Range(-1, 1), r.Range(-1, 1)).normalized;
                dir = (dir - band * Vector3.Dot(dir, band) * .75f).normalized;
                float dist = r.Range(outer * 1.4f, outer * 4.5f) + 30000;
                float size = r.Range(.25f, .7f) * dist;
                var tint = Color.Lerp(Color.Lerp(B, A, r.Next()), C, r.Next() * .5f) * r.Range(.05f, .16f);
                var mat = Mats.Glow(tint, tex[i % tex.Length]);
                var t = Quad(transform, "Nebulosa", mat); t.position = dir * dist;
                banks.Add((t, size));
            }

            // twinkling bright stars in 8 groups that pulse out of phase
            var starTex = StarTexture(64);
            for (int g = 0; g < 8; g++)
            {
                float k = r.Next();
                var c = k < .25f ? new Color(1f, .8f, .6f) : k < .5f ? new Color(.7f, .85f, 1f) : k < .6f ? new Color(1f, .65f, .8f) : new Color(1f, .97f, .9f);
                c *= r.Range(2.5f, 5f);
                starGroups.Add(Mats.Glow(c, starTex)); groupColor.Add(c); groupPhase.Add(r.Range(0, 6.28f));
            }
            int n = 320; starDirs = new Vector3[n]; starScale = new float[n];
            for (int i = 0; i < n; i++)
            {
                float u = r.Next() * 2 - 1, th = r.Next() * Mathf.PI * 2, rr = Mathf.Sqrt(1 - u * u);
                starDirs[i] = new Vector3(rr * Mathf.Cos(th), u, rr * Mathf.Sin(th));
                starScale[i] = StarSphere * Mathf.Lerp(.0025f, .009f, Mathf.Pow(r.Next(), 4));
                stars.Add(Quad(transform, "Estrela cintilante", starGroups[i % starGroups.Count]));
            }

            // rays around the central star
            raysColor = Color.Lerp(sys.Star.Color, Color.white, .3f) * .5f;
            raysMat = Mats.Glow(raysColor, RaysTexture(Rng.Stream(sys.Seed, "rays"), 512));
            rays = Quad(transform, "Raios da estrela", raysMat); rays.position = Vector3.zero; raysSize = starR * 22f;

            // dust motes
            var moteMat = Mats.Glow(new Color(1f, .9f, .75f) * .6f, starTex);
            for (int i = 0; i < 140; i++)
            {
                var t = Quad(transform, "Poeira", moteMat);
                t.localScale = Vector3.one * r.Range(.08f, .22f);
                t.position = new Vector3(r.Range(-1, 1), r.Range(-1, 1), r.Range(-1, 1)) * MoteBox;
                motes.Add(t);
            }
        }

        void LateUpdate()
        {
            var cam = Camera.main; if (!cam) return;
            var cp = cam.transform.position; var cr = cam.transform.rotation;
            foreach (var (t, size) in banks) { t.rotation = Quaternion.LookRotation(t.position - cp); t.localScale = Vector3.one * size; }
            for (int i = 0; i < stars.Count; i++)
            {
                var t = stars[i]; t.position = cp + starDirs[i] * StarSphere;
                t.rotation = Quaternion.LookRotation(starDirs[i]); t.localScale = Vector3.one * starScale[i];
            }
            float time = Time.time;
            for (int g = 0; g < starGroups.Count; g++)
            {
                float tw = .55f + .45f * Mathf.Sin(time * (1.3f + g * .37f) + groupPhase[g]) * Mathf.Sin(time * (2.9f + g * .21f) + groupPhase[g] * 2);
                starGroups[g].SetColor("_UnlitColor", groupColor[g] * tw);
            }
            if (rays)
            {
                rays.rotation = Quaternion.LookRotation(rays.position - cp) * Quaternion.Euler(0, 0, time * 1.5f);
                rays.localScale = Vector3.one * raysSize;
            }
            // motes wrap around the camera inside a box
            foreach (var t in motes)
            {
                var p = t.position - cp;
                p.x = Mathf.Repeat(p.x + MoteBox, MoteBox * 2) - MoteBox;
                p.y = Mathf.Repeat(p.y + MoteBox, MoteBox * 2) - MoteBox;
                p.z = Mathf.Repeat(p.z + MoteBox, MoteBox * 2) - MoteBox;
                t.position = cp + p; t.rotation = cr;
            }
        }

        // soft billowing cloud, premultiplied (fades to black at the edge)
        static Texture2D CloudTexture(Noise n, int size)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size * 2 - 1, v = (y + .5f) / size * 2 - 1;
                    float w = n.Fbm(u * 1.5f, v * 1.5f, 3.3f, 3);
                    float d = Mathf.Sqrt(u * u + v * v) + w * .35f;
                    float fall = Mathf.Clamp01(1 - d); fall *= fall * (3 - 2 * fall);
                    float c = Mathf.Max(0, n.Fbm(u * 3 + w, v * 3 - w, 1.7f, 6) + .25f) * 1.6f;
                    float val = Mathf.Clamp01(c * fall);
                    byte b = (byte)(val * 255);
                    px[y * size + x] = new Color32(b, b, b, b);
                }
            return TextureGen.Upload(px, size, size, true, TextureWrapMode.Clamp);
        }

        // a round glow with a faint cross, premultiplied
        static Texture2D StarTexture(int size)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size * 2 - 1, v = (y + .5f) / size * 2 - 1, d = Mathf.Sqrt(u * u + v * v);
                    float val = Mathf.Exp(-d * d * 18f) + .25f * Mathf.Exp(-d * 5f) * Mathf.Clamp01(1 - d)
                              + .35f * (Mathf.Exp(-Mathf.Abs(u) * 40f) + Mathf.Exp(-Mathf.Abs(v) * 40f)) * Mathf.Clamp01(1 - d);
                    byte b = (byte)(Mathf.Clamp01(val) * 255);
                    px[y * size + x] = new Color32(b, b, b, b);
                }
            return TextureGen.Upload(px, size, size, true, TextureWrapMode.Clamp);
        }

        // thin radial rays of varying length, premultiplied
        static Texture2D RaysTexture(Rng r, int size)
        {
            const int count = 90;
            var len = new float[count]; var wid = new float[count];
            for (int i = 0; i < count; i++) { len[i] = r.Range(.25f, 1f); wid[i] = r.Range(.004f, .02f); }
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size * 2 - 1, v = (y + .5f) / size * 2 - 1, d = Mathf.Sqrt(u * u + v * v);
                    float a = (Mathf.Atan2(v, u) / (Mathf.PI * 2) + .5f) * count;
                    int i = Mathf.FloorToInt(a) % count; float f = a - Mathf.Floor(a) - .5f;
                    float ray = Mathf.Exp(-f * f / (wid[i] * count)) * Mathf.Clamp01(1 - d / len[i]);
                    float val = ray * .7f + Mathf.Exp(-d * 7f) * .6f;
                    byte b = (byte)(Mathf.Clamp01(val) * 255);
                    px[y * size + x] = new Color32(b, b, b, b);
                }
            return TextureGen.Upload(px, size, size, true, TextureWrapMode.Clamp);
        }
    }
}
