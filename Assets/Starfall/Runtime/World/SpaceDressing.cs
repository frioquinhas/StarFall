// Everything that dresses open space on top of the painted sky cubemap (Starfall.Flight.SkyPainter):
//  - pin-sharp point stars as geometry: thousands, crowding along the galactic band, a few bright ones with glints;
//  - distant galaxies;
//  - the central star restyled: a boiling surface with limb darkening and layered soft corona glows;
//  - a few faint dust motes around the camera so motion reads even in empty space.
// Fly-through nebulae and stardust live in Starfall.Flight.Nebulae; speed effects in Starfall.Flight.FlightFx.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Flight;
using Starfall.Gen;
using UnityEngine;

namespace Starfall.World
{
    public sealed class SpaceDressing : MonoBehaviour
    {
        const float SkyDistance = 1.2e6f, MoteBox = 160f;
        Transform skyRoot; readonly List<Transform> motes = new(); readonly List<(Material m, Transform t, float speed)> coronaSpin = new();

        public static SpaceDressing Build(StarSystem sys, Transform root, float starRadius)
        {
            var go = new GameObject("Ambiente espacial"); go.transform.SetParent(root, false);
            var d = go.AddComponent<SpaceDressing>();
            if (SpriteKit.Available) d.Make(sys, root, starRadius);
            return d;
        }

        void Make(StarSystem sys, Transform root, float starR)
        {
            skyRoot = new GameObject("Céu próximo").transform; skyRoot.SetParent(transform, false);
            BuildStars(sys);
            BuildGalaxies(sys);
            RestyleStar(sys, root, starR);
            var r = Rng.Stream(sys.Seed, "motes");
            var moteMat = Mats.Glow(new Color(1f, .92f, .8f) * .25f, SpriteKit.Star(32));
            var quad = MeshGen.Quad(1);
            for (int i = 0; i < 70; i++)
            {
                var go = new GameObject("Poeira"); go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = moteMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.transform.localScale = Vector3.one * r.Range(.06f, .16f);
                go.transform.position = new Vector3(r.Range(-1, 1), r.Range(-1, 1), r.Range(-1, 1)) * MoteBox;
                motes.Add(go.transform);
            }
        }

        // ---------------- point stars ----------------
        static Color StarColor(Rng r)
        {
            float t = r.Next();
            // mostly natural star colours, with a sprinkle of the film's fantasy hues
            if (t < .10f) return new Color(.62f, .74f, 1f);      // blue giant
            if (t < .38f) return new Color(.86f, .91f, 1f);      // white-blue
            if (t < .62f) return new Color(1f, .97f, .9f);       // white
            if (t < .78f) return new Color(1f, .86f, .62f);      // yellow
            if (t < .88f) return new Color(1f, .68f, .45f);      // orange
            if (t < .93f) return new Color(1f, .5f, .38f);       // red
            if (t < .96f) return new Color(.8f, .6f, 1f);        // violet
            if (t < .98f) return new Color(.55f, 1f, .9f);       // teal
            return new Color(1f, .62f, .82f);                     // rose
        }

        void BuildStars(StarSystem sys)
        {
            var r = Rng.Stream(sys.Seed, "pointstars-v2");
            var band = sys.NebulaBand; var core = SkyPainter.GalacticCore(sys);
            var list = new List<SpriteDef>(); var bright = new List<SpriteDef>();
            const int total = 14000;
            for (int i = 0; i < total; i++)
            {
                Vector3 d;
                float k = r.Next();
                if (k < .55f) { float u = r.Next() * 2 - 1, th = r.Next() * Mathf.PI * 2, rr = Mathf.Sqrt(1 - u * u); d = new Vector3(rr * Mathf.Cos(th), u, rr * Mathf.Sin(th)); }
                else
                {
                    // crowd into the band, thicker towards the galactic core
                    float u = r.Next() * 2 - 1, th = r.Next() * Mathf.PI * 2, rr = Mathf.Sqrt(1 - u * u);
                    d = new Vector3(rr * Mathf.Cos(th), u, rr * Mathf.Sin(th));
                    float squeeze = k < .85f ? r.Range(.85f, .97f) : r.Range(.94f, .995f);
                    d = (d - band * Vector3.Dot(d, band) * squeeze).normalized;
                    if (k > .93f) d = Vector3.Slerp(d, core, r.Range(.2f, .7f)).normalized;
                }
                // magnitudes: most stars barely visible, very few bright
                float m = Mathf.Pow(r.Next(), 7f);
                float ang = Mathf.Lerp(.00055f, .0034f, Mathf.Pow(m, .6f));
                var c = StarColor(r) * Mathf.Lerp(.35f, 2.6f, m);
                c.a = 1;
                var s = new SpriteDef { Pos = d * SkyDistance, Size = ang * SkyDistance, Color = c, Twinkle = r.Chance(.25f) ? r.Range(.05f, 1f) : 0, Cell = -1 };
                (m > .55f ? bright : list).Add(s);
            }
            var dim = SpriteKit.Material(SpriteKit.Star(32), Color.white, 1f); dim.renderQueue = 2750;   // HDRP pre-refraction queue: before rings, atmospheres and clouds
            SpriteKit.Renderer(skyRoot, "Estrelas", SpriteKit.Build(list), dim);
            // the brightest few get a larger sprite with a soft glint
            for (int i = 0; i < bright.Count; i++) { var b = bright[i]; b.Size *= 2.6f; b.Color *= .9f; bright[i] = b; }
            var glint = SpriteKit.Material(SpriteKit.Star(128), Color.white, 1f); glint.renderQueue = 2750;
            SpriteKit.Renderer(skyRoot, "Estrelas brilhantes", SpriteKit.Build(bright), glint);
        }

        void BuildGalaxies(StarSystem sys)
        {
            var r = Rng.Stream(sys.Seed, "galaxies");
            int n = r.Int(3, 6);
            for (int i = 0; i < n; i++)
            {
                var tex = SpriteKit.Galaxy(Rng.Stream(sys.Seed, "galaxy" + i));
                var d = new Vector3(r.Range(-1, 1), r.Range(-1, 1), r.Range(-1, 1)).normalized;
                // galaxies are seen away from the band, where the sky is clear
                d = (d + sys.NebulaBand * Mathf.Sign(Vector3.Dot(d, sys.NebulaBand)) * .6f).normalized;
                float ang = r.Range(.008f, .03f);
                var mat = SpriteKit.Material(tex, Color.white, r.Range(.25f, .5f)); mat.renderQueue = 2750;
                SpriteKit.Renderer(skyRoot, "Galáxia", SpriteKit.Build(new[] { new SpriteDef { Pos = d * SkyDistance * .98f, Size = ang * SkyDistance, Color = Color.white, Rotation = r.Range(0, 6.28f), Cell = -1 } }), mat);
            }
        }

        // ---------------- the central star ----------------
        void RestyleStar(StarSystem sys, Transform root, float starR)
        {
            var star = root.Find("Estrela"); if (!star) return;
            var col = Color.Lerp(sys.Star.Color, new Color(1f, .72f, .38f), .45f);   // the film's suns are warm and golden
            var sh = Shader.Find("Starfall/StarSurface");
            if (sh != null && sh.isSupported && star.TryGetComponent(out MeshRenderer mr))
            {
                var m = new Material(sh) { renderQueue = 2990 };
                m.SetColor("_Color", col); m.SetFloat("_Intensity", 2.5f);
                mr.sharedMaterial = m;
            }
            var corona = star.Find("Coroa"); if (corona && corona.TryGetComponent(out MeshRenderer coronaR)) coronaR.enabled = false;
            // layered glows: tight bright rim, warm halo, very wide faint bloom
            // glow layers that start bright right at the limb and fall away smoothly (no rings, no edges)
            var layers = new[] { (1.5f, 1.2f, .10f), (2.6f, .45f, .22f), (6f, .12f, .45f), (16f, .03f, .8f) };
            foreach (var (size, gain, width) in layers)
            {
                var c = Color.Lerp(col, Color.white, size < 2 ? .45f : .1f) * gain; c.a = 1;
                var gm = SpriteKit.Material(SpriteKit.Halo(1f / size, width), Color.white, 1f);
                // a glow layer fades away once the camera is inside it, so a close pass is not a wall of haze
                SpriteKit.Fade(gm, .55f, 1.1f);
                SpriteKit.Renderer(star, "Coroa suave", SpriteKit.Build(new[] { new SpriteDef { Size = starR * size, Color = c, Cell = -1 } }, null, starR * 30), gm);
            }
            // slowly turning streamers, two layers turning opposite ways
            var cr = Rng.Stream(sys.Seed, "corona");
            for (int i = 0; i < 2; i++)
            {
                var cm = SpriteKit.Material(SpriteKit.Corona(cr, 512, i == 0 ? 1f / 3.2f : 1f / 4.4f), Color.white, 1f); SpriteKit.Fade(cm, .5f, 1f);
                var c = Color.Lerp(col, Color.white, .25f) * (i == 0 ? .5f : .3f); c.a = 1;
                var t = SpriteKit.Renderer(star, "Serpentinas da coroa", SpriteKit.Build(new[] { new SpriteDef { Size = starR * (i == 0 ? 3.2f : 4.4f), Color = c, Rotation = i * 1.3f, Cell = -1 } }, null, starR * 30), cm).transform;
                coronaSpin.Add((cm, t, i == 0 ? .01f : -.006f));
            }
        }

        void OnEnable() { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += BeforeCamera; }
        void OnDisable() { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= BeforeCamera; }
        void BeforeCamera(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera cam) { if (skyRoot && cam.cameraType == CameraType.Game) skyRoot.position = cam.transform.position; }

        static readonly List<Vector4> uvTmp = new();
        static List<Vector4> Spin(Mesh m, float angle)
        {
            uvTmp.Clear(); m.GetUVs(0, uvTmp);
            for (int i = 0; i < uvTmp.Count; i++) { var v = uvTmp[i]; v.z = angle; uvTmp[i] = v; }
            return uvTmp;
        }

        void LateUpdate()
        {
            var cam = Camera.main; if (!cam || !skyRoot) return;
            var cp = cam.transform.position; var cr = cam.transform.rotation;
            skyRoot.position = cp; skyRoot.rotation = Quaternion.identity;
            // streamers turn by rolling the sprite mesh about the view axis
            foreach (var (m, t, speed) in coronaSpin) if (t) t.GetComponent<MeshFilter>().sharedMesh.SetUVs(0, Spin(t.GetComponent<MeshFilter>().sharedMesh, Time.time * speed));
            foreach (var t in motes)
            {
                var p = t.position - cp;
                p.x = Mathf.Repeat(p.x + MoteBox, MoteBox * 2) - MoteBox;
                p.y = Mathf.Repeat(p.y + MoteBox, MoteBox * 2) - MoteBox;
                p.z = Mathf.Repeat(p.z + MoteBox, MoteBox * 2) - MoteBox;
                t.position = cp + p; t.rotation = cr;
            }
        }
    }
}
