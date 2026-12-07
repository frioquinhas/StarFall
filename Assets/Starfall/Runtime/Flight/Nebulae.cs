// Nebulae and stardust streams you can fly into.
// Each system gets a few deterministic clouds placed between the orbits, clear of planets and the port.
//  - from afar a cloud is a soft glowing mass; closer, hundreds of lit puffs give it depth and parallax;
//  - inside, HDRP fog (with volumetric scattering of the starlight) closes in, wisps and glittering motes
//    stream past the camera, and in nebulae (not dust) ion lightning flickers with thunder;
//  - gameplay: inside a cloud the jump drive will not spool, cruise is throttled and speeds drop (ShipDrive).
// Cloud data is built on every machine (the server needs it for the drive rules); visuals only with graphics.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using Starfall.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Starfall.Flight
{
    public sealed class NebulaCloud
    {
        public string Name; public bool Dust; public float Radius, Elongation = 1, Peak = 1;
        public Quaternion Rotation = Quaternion.identity;
        public Color Core, Mid, Rim;
        public Transform Anchor;          // child of the system root, so it follows any origin shift
        public Noise Noise;
        public Vector3 Center => Anchor ? Anchor.position : Vector3.zero;

        /// <summary>0 outside, up to Peak in the thick of the cloud.</summary>
        public float Density(Vector3 p)
        {
            if (!Anchor) return 0;
            var l = Quaternion.Inverse(Rotation) * (p - Anchor.position); l.x /= Elongation;
            float d = l.magnitude / Radius; if (d >= 1.25f) return 0;
            float s = 2.2f / Radius;
            float n = Noise.Fbm(l.x * s + 11.3f, l.y * s - 4.1f, l.z * s + 2.7f, 3);
            float shape = d + n * .6f;
            return Mathf.Clamp01((1 - shape) * 2.4f) * Peak;
        }

        public Color ColorAt(float d) => d < .4f ? Color.Lerp(Core, Mid, d / .4f) : Color.Lerp(Mid, Rim, (d - .4f) / .6f);
    }

    public sealed class Nebulae : MonoBehaviour
    {
        public static Nebulae Instance { get; private set; }
        public readonly List<NebulaCloud> Clouds = new();
        /// <summary>Lightning struck at a world position (for thunder).</summary>
        public static event System.Action<Vector3> Lightning;

        public static float DensityAt(Vector3 p) { if (!Instance) return 0; float best = 0; foreach (var c in Instance.Clouds) best = Mathf.Max(best, c.Density(p)); return best; }
        public static NebulaCloud CloudAt(Vector3 p, out float density)
        {
            density = 0; NebulaCloud best = null; if (!Instance) return null;
            foreach (var c in Instance.Clouds) { float d = c.Density(p); if (d > density) { density = d; best = c; } }
            return best;
        }

        StarSystem builtFor; Transform container;
        // camera-local layers
        Transform localRoot; Mesh moteMesh, wispMesh; Material moteMat, wispMat; MeshRenderer moteR, wispR;
        readonly List<SpriteDef> motes = new(), wisps = new();
        const float MoteBox = 320f, WispBox = 1800f;
        Volume fogVolume; Fog fog; float fogWeight, flash;
        LocalVolumetricFog localFog; const float FogCell = 1000f;
        Material[] boltMats; Transform bolt, boltGlow; Material boltGlowMat; float boltAge = 99, nextBolt = 3;
        NebulaCloud current; float currentDensity;
        readonly System.Random jitter = new();

        public NebulaCloud Current => current;
        public float CurrentDensity => currentDensity;

        void Awake() { Instance = this; RenderPipelineManager.beginCameraRendering += BeforeCamera; }
        void OnDestroy() { RenderPipelineManager.beginCameraRendering -= BeforeCamera; }
        // a camera that jumped (a cut, a test shot) gets the right fog and local clouds in the very frame it renders
        void BeforeCamera(ScriptableRenderContext ctx, Camera cam) { if (cam == Camera.main && (cam.transform.position - lastCam).sqrMagnitude > 1500f * 1500f) Refresh(cam, 0, true); }
        Vector3 lastCam;
        /// <summary>Drop the cloud fog at once (a camera cut out of a cloud).</summary>
        public void FogOff() { fogWeight = 0; currentDensity = 0; if (fogVolume) fogVolume.enabled = false; if (localFog) localFog.enabled = false; }

        void Update()
        {
            var U = Universe.Instance;
            if (U == null || !U.Ready || U.Star == null) { if (builtFor != null) Clear(); return; }
            if (builtFor != U.Sys || container == null) Build(U);
        }

        void Clear()
        {
            builtFor = null; Clouds.Clear();
            if (container) Destroy(container.gameObject);
            current = null; currentDensity = 0;
        }

        // ---------------- generation ----------------
        static readonly string[] Syl = { "vés", "per", "ca", "lío", "ra", "mé", "lis", "or", "fé", "ia", "tá", "lia", "sé", "ne", "au", "ro", "zul", "mi", "ra", "dan" };
        static string Word(Rng r) { int n = r.Int(2, 3); var s = ""; for (int i = 0; i < n; i++) s += Syl[r.Int(0, Syl.Length - 1)]; return char.ToUpper(s[0]) + s.Substring(1); }

        void Build(Universe U)
        {
            Clear();
            builtFor = U.Sys;
            var sys = U.Sys; var star = U.Star; var root = star.T.parent;
            container = new GameObject("Nebulosas").transform; container.SetParent(root, false);
            float outer = 0; foreach (var b in U.Bodies) if (!b.IsStar) outer = Mathf.Max(outer, Vector3.Distance(b.Center, star.Center));
            if (outer <= 0) outer = 100000;
            var r = Rng.Stream(sys.Seed, "nebulae-v1");
            int nebs = r.Int(2, 3), dusts = r.Int(1, 2);
            var A = sys.NebulaPalette[0]; var B = sys.NebulaPalette[1]; var C = sys.NebulaPalette[2];
            for (int i = 0; i < nebs + dusts; i++)
            {
                bool dust = i >= nebs;
                for (int tries = 0; tries < 40; tries++)
                {
                    float ang = r.Range(0, Mathf.PI * 2), dist = r.Range(.3f, 1.2f) * outer;
                    float R = outer * (dust ? r.Range(.035f, .06f) : r.Range(.05f, .09f));
                    var pos = star.Center + new Vector3(Mathf.Cos(ang) * dist, r.Range(-.06f, .06f) * outer, Mathf.Sin(ang) * dist);
                    float elong = dust ? r.Range(3f, 5f) : r.Range(1f, 1.6f);
                    float reach = R * elong;
                    bool ok = true;
                    foreach (var b in U.Bodies) if (Vector3.Distance(pos, b.Center) < reach * 1.1f + b.Radius * 3f + 3000f) { ok = false; break; }
                    if (ok && U.Port != null && Vector3.Distance(pos, U.Port.Center) < reach + 10000f) ok = false;
                    if (ok) foreach (var c in Clouds) if (Vector3.Distance(pos, c.Center) < reach + c.Radius * c.Elongation + 5000f) { ok = false; break; }
                    if (!ok) continue;
                    var anchor = new GameObject(dust ? "Poeira estelar" : "Nebulosa").transform; anchor.SetParent(container, false); anchor.position = pos;
                    var cloud = new NebulaCloud
                    {
                        Dust = dust, Radius = R, Elongation = elong, Anchor = anchor, Peak = dust ? .7f : 1f,
                        Rotation = Quaternion.Euler(r.Range(-20, 20), r.Range(0, 360), r.Range(-30, 30)),
                        Noise = new Noise(Rng.Stream(sys.Seed, "nebula-shape" + i)),
                    };
                    if (dust)
                    {
                        cloud.Name = r.Pick(new[] { "Rio de poeira", "Poeira estelar", "Cauda dourada", "Areal" }) + " de " + Word(r);
                        cloud.Core = new Color(1f, .86f, .55f); cloud.Mid = Color.Lerp(A, new Color(1f, .8f, .5f), .5f); cloud.Rim = Color.Lerp(C, A, .5f);
                    }
                    else
                    {
                        cloud.Name = r.Pick(new[] { "Nebulosa", "Véu", "Nuvem", "Maré" }) + " de " + Word(r);
                        // each nebula leans to a different corner of the system palette
                        var cols = new[] { A, B, C }; int k = i % 3;
                        cloud.Core = Color.Lerp(cols[k], Color.white, .35f) * 1.2f; cloud.Mid = cols[(k + 2) % 3]; cloud.Rim = Color.Lerp(cols[(k + 1) % 3], B, .4f);
                    }
                    cloud.Core = SpriteKit.Saturate(cloud.Core, 1.35f); cloud.Mid = SpriteKit.Saturate(cloud.Mid, 1.6f); cloud.Rim = SpriteKit.Saturate(cloud.Rim, 1.6f);
                    Clouds.Add(cloud);
                    break;
                }
            }
            if (Application.isBatchMode || !SpriteKit.Available) return;
            foreach (var c in Clouds) BuildVisual(c, Rng.Stream(sys.Seed, "nebula-look-" + c.Name));
            BuildLocal(sys);
        }

        void BuildVisual(NebulaCloud c, Rng r)
        {
            var atlas = SpriteKit.CloudAtlas(builtFor.Seed + c.Name);
            var star = SpriteKit.Star();
            var list = new List<SpriteDef>();
            float R = c.Radius;
            Vector3 L(Vector3 world) => world - c.Center;   // meshes live at the anchor, unrotated

            // far glow
            for (int i = 0; i < 5; i++)
                list.Add(new SpriteDef { Pos = c.Rotation * new Vector3(r.Range(-.3f, .3f) * R * c.Elongation, r.Range(-.15f, .15f) * R, r.Range(-.2f, .2f) * R), Size = R * c.Elongation * r.Range(.9f, 1.3f) * (c.Dust ? .7f : 1f), Color = (i == 0 ? c.Core : i % 2 == 0 ? c.Mid : c.Rim) * (c.Dust ? .3f : .6f), Rotation = r.Range(0, 6.28f), Cell = i % 4 });
            var farMat = SpriteKit.Material(atlas, Color.white, 1f, .15f); SpriteKit.Fade(farMat, .45f, .9f);
            SpriteKit.Renderer(c.Anchor, "Brilho distante", SpriteKit.Build(list), farMat);

            // puffs that give the cloud its body, lit from the star: bright backlit edges facing it, dark dusty hearts
            list.Clear();
            var U = Universe.Instance; var toStar = U != null && U.Star != null ? (U.Star.Center - c.Center).normalized : Vector3.up;
            int puffs = c.Dust ? 240 : 400, guard = 0;
            while (list.Count < puffs && guard++ < puffs * 40)
            {
                var lp = new Vector3(r.Range(-1, 1) * c.Elongation, r.Range(-1, 1), r.Range(-1, 1)) * R;
                var wp = c.Center + c.Rotation * lp;
                float dens = c.Density(wp); if (dens < .15f || r.Next() > dens) continue;
                var q = Quaternion.Inverse(c.Rotation) * (wp - c.Center); q.x /= c.Elongation; float dn = q.magnitude / R;
                float facing = Vector3.Dot((wp - c.Center).normalized, toStar);
                float light = Mathf.Lerp(.25f, 1.7f, Mathf.SmoothStep(0, 1, facing * .6f + .45f)) * Mathf.Lerp(.55f, 1.2f, dn);
                var col = SpriteKit.Saturate(c.ColorAt(dn), c.Dust ? 1f : 1.25f) * r.Range(.75f, 1.15f) * light * (c.Dust ? .2f : .3f);
                col.a = Mathf.Lerp(.95f, .25f, dn);   // dense hearts dim what lies behind them
                if (facing > .55f && dn > .55f) col = Color.Lerp(col, c.Core * .6f, .35f);   // hot rim on the star side
                // dark dust lanes on the shadowed side: sculpted silhouettes against the glow
                if (!c.Dust && facing < -.05f && dn > .3f && r.Next() < .16f) { col = c.Rim * .025f; col.a = .9f; }
                list.Add(new SpriteDef { Pos = L(wp), Size = R * (c.Dust ? r.Range(.1f, .26f) * .7f : r.Range(.16f, .38f)), Color = col * (c.Dust ? .75f : .6f), Rotation = r.Range(0, 6.28f), Cell = r.Int(0, 3) });
            }
            var puffMat = SpriteKit.Material(atlas, Color.white, 1f, .55f); SpriteKit.Fade(puffMat, .3f, 1.1f);
            SpriteKit.Renderer(c.Anchor, "Nuvens", SpriteKit.Build(list), puffMat);

            // young hot stars buried in the nebula, lighting the gas around them from inside
            if (!c.Dust)
            {
                list.Clear();
                int hot = r.Int(2, 4);
                var halo = SpriteKit.Halo(.05f, .6f);
                for (int h = 0, tries = 0; h < hot && tries < 200; tries++)
                {
                    var lp = new Vector3(r.Range(-.5f, .5f) * c.Elongation, r.Range(-.5f, .5f), r.Range(-.5f, .5f)) * R;
                    var wp = c.Center + c.Rotation * lp;
                    if (c.Density(wp) < .45f) continue;
                    h++;
                    var gc = Color.Lerp(c.Core, Color.white, .2f) * .7f; gc.a = 0;
                    list.Add(new SpriteDef { Pos = L(wp), Size = R * r.Range(.35f, .6f), Color = gc, Rotation = r.Range(0, 6.28f), Cell = -1 });
                    var sc = Color.Lerp(c.Core, Color.white, .6f) * 2.5f; sc.a = 0;
                    list.Add(new SpriteDef { Pos = L(wp), Size = R * .06f, Color = sc, Cell = -1 });
                }
                var hm = SpriteKit.Material(halo, Color.white, 1f); SpriteKit.Fade(hm, .25f, .8f);
                SpriteKit.Renderer(c.Anchor, "Estrelas ionizantes", SpriteKit.Build(list), hm);
            }

            // embedded stars and, for dust, a glittering haze
            list.Clear();
            int glints = c.Dust ? 2500 : 60;
            guard = 0;
            while (list.Count < glints && guard++ < glints * 30)
            {
                var lp = new Vector3(r.Range(-1, 1) * c.Elongation, r.Range(-1, 1), r.Range(-1, 1)) * R;
                var wp = c.Center + c.Rotation * lp;
                if (c.Density(wp) < .2f) continue;
                var col = Color.Lerp(Color.white, c.Core, r.Next() * .6f); col.a = 1;
                list.Add(new SpriteDef { Pos = L(wp), Size = c.Dust ? r.Range(6f, 30f) : r.Range(60f, 260f), Color = col * (c.Dust ? 2.5f : 6f), Twinkle = r.Range(.05f, 1f), Cell = -1 });
            }
            var glintMat = SpriteKit.Material(star, Color.white, 1f); SpriteKit.Fade(glintMat, 0, 0, c.Dust ? R * .3f : R * 4, c.Dust ? R * .8f : R * 8);
            SpriteKit.Renderer(c.Anchor, c.Dust ? "Poeira cintilante" : "Estrelas embebidas", SpriteKit.Build(list), glintMat);
        }

        void BuildLocal(StarSystem sys)
        {
            localRoot = new GameObject("Nebulosa à volta da câmara").transform; localRoot.SetParent(container, false);
            var r = Rng.Stream(sys.Seed, "nebula-local");
            for (int i = 0; i < 700; i++)
                motes.Add(new SpriteDef { Pos = new Vector3(r.Range(-1, 1), r.Range(-1, 1), r.Range(-1, 1)) * MoteBox, Size = r.Range(.5f, 2.2f), Color = Color.white, Twinkle = r.Range(.05f, 1f), Cell = -1 });
            for (int i = 0; i < 36; i++)
                wisps.Add(new SpriteDef { Pos = new Vector3(r.Range(-1, 1), r.Range(-1, 1), r.Range(-1, 1)) * WispBox, Size = r.Range(140f, 420f), Color = Color.white, Rotation = r.Range(0, 6.28f), Cell = r.Int(0, 3) });
            moteMat = SpriteKit.Material(SpriteKit.Star(), Color.white, 0f);
            wispMat = SpriteKit.Material(SpriteKit.CloudAtlas(sys.Seed + "wisp"), Color.white, 0f, .3f); SpriteKit.Fade(wispMat, .35f, 1.3f);
            moteMesh = SpriteKit.Build(motes); wispMesh = SpriteKit.Build(wisps);
            moteR = SpriteKit.Renderer(localRoot, "Poeira", moteMesh, moteMat);
            wispR = SpriteKit.Renderer(localRoot, "Fiapos", wispMesh, wispMat);

            // fog: weight follows how deep the camera is in a cloud
            var vgo = new GameObject("Nevoeiro da nebulosa"); vgo.transform.SetParent(container, false);
            fogVolume = vgo.AddComponent<Volume>(); fogVolume.isGlobal = true; fogVolume.priority = 55; fogVolume.weight = 0; fogVolume.enabled = false;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>(); fogVolume.sharedProfile = prof;
            fog = prof.Add<Fog>(true);
            fog.enabled.Override(true);
            fog.colorMode.Override(FogColorMode.ConstantColor);
            fog.color.Override(Color.black);
            fog.meanFreePath.Override(3000f);
            fog.baseHeight.Override(1e8f); fog.maximumHeight.Override(2e8f);
            fog.maxFogDistance.Override(5e6f);
            fog.enableVolumetricFog.Override(true);
            fog.albedo.Override(Color.white);
            fog.anisotropy.Override(.55f);
            fog.depthExtent.Override(2500f);

            // true volumetric wisps around the camera: a noise-masked local fog box, snapped to the noise period
            // so the pattern stays fixed in the world while the box follows the camera
            var lgo = new GameObject("Nevoeiro volumétrico"); lgo.transform.SetParent(container, false);
            localFog = lgo.AddComponent<LocalVolumetricFog>();
            var lp = localFog.parameters;
            lp.size = Vector3.one * FogCell * 3f;
            lp.volumeMask = NoiseVolume(Rng.Stream(sys.Seed, "fog3d"), 48);
            lp.textureTiling = Vector3.one * 3f;
            lp.textureScrollingSpeed = new Vector3(.004f, .002f, .003f);
            lp.positiveFade = Vector3.one * .3f; lp.negativeFade = Vector3.one * .3f;
            lp.meanFreePath = 800f; lp.albedo = Color.white;
            localFog.parameters = lp;
            localFog.enabled = false;

            // lightning
            var br = Rng.Stream(sys.Seed, "bolts");
            boltMats = new Material[3];
            for (int i = 0; i < 3; i++) boltMats[i] = SpriteKit.Material(SpriteKit.Bolt(br), new Color(.85f, .8f, 1f), 0f);
            bolt = SpriteKit.Renderer(container, "Relâmpago", SpriteKit.Build(new[] { new SpriteDef { Size = 1, Color = Color.white, Cell = -1 } }), boltMats[0]).transform;
            boltGlowMat = SpriteKit.Material(SpriteKit.Star(), Color.white, 0f);
            boltGlow = SpriteKit.Renderer(container, "Clarão", SpriteKit.Build(new[] { new SpriteDef { Size = 1, Color = Color.white, Cell = -1 } }), boltGlowMat).transform;
        }

        // ---------------- per frame ----------------
        void LateUpdate() { var cam = Camera.main; if (cam) Refresh(cam, Time.deltaTime, false); }

        void Refresh(Camera cam, float dt, bool snap)
        {
            if (container == null || localRoot == null) return;
            var cp = cam.transform.position; lastCam = cp;
            current = CloudAt(cp, out float dens);
            currentDensity = snap ? dens : Mathf.MoveTowards(currentDensity, dens, dt * 1.5f);
            float k = currentDensity;
            var tint = current != null ? current.Mid : Color.white;
            var tintCore = current != null ? current.Core : Color.white;

            // motes and wisps wrap around the camera
            localRoot.position = cp; localRoot.rotation = Quaternion.identity;
            bool showLocal = k > .01f;
            moteR.enabled = wispR.enabled = showLocal;
            if (showLocal)
            {
                Wrap(motes, cp, MoteBox, moteMesh);
                Wrap(wisps, cp, WispBox, wispMesh);
                moteMat.SetColor("_Tint", Color.Lerp(tintCore, Color.white, .3f));
                moteMat.SetFloat("_Intensity", k * (current != null && current.Dust ? 9f : 4f));
                wispMat.SetColor("_Tint", SpriteKit.Saturate(tint, 1.3f));
                wispMat.SetFloat("_Intensity", k * (current != null && current.Dust ? .2f : .35f));
            }

            // fog
            float wantFog = Mathf.Clamp01(k * (current != null && current.Dust ? .6f : 1.3f));
            fogWeight = snap ? wantFog : Mathf.MoveTowards(fogWeight, wantFog, dt * .8f);
            // weight stays 1: a partial weight blends with HDRP's default fog (grey, 400 m) and paints a grey wall.
            // How thick it is comes from the mean free path instead, faded in log space.
            fogVolume.enabled = fogWeight > .002f; fogVolume.weight = 1;
            if (current != null)
            {
                var fc = (current.Dust ? new Color(.16f, .12f, .32f) * .25f : SpriteKit.Saturate(Color.Lerp(current.Rim, current.Mid, .35f), 1.3f) * .07f) * (1 + flash * 6f);
                fog.color.value = fc;
                fog.albedo.value = current.Dust ? new Color(.35f, .3f, .45f) : Color.Lerp(current.Core, Color.white, .3f);
                float mfp = current.Dust ? 16000f : Mathf.Lerp(10000f, 3500f, k);
                fog.meanFreePath.value = Mathf.Exp(Mathf.Lerp(Mathf.Log(4e6f), Mathf.Log(mfp), fogWeight));
                // dust streams: plain distance fog only, volumetric scattering turned them into a beige wall
                fog.enableVolumetricFog.value = !current.Dust;
            }

            if (localFog)
            {
                localFog.enabled = current != null && !current.Dust && k > .03f;
                if (localFog.enabled)
                {
                    localFog.transform.position = new Vector3(Mathf.Round(cp.x / FogCell) * FogCell, Mathf.Round(cp.y / FogCell) * FogCell, Mathf.Round(cp.z / FogCell) * FogCell);
                    var lp = localFog.parameters;
                    lp.albedo = SpriteKit.Saturate(Color.Lerp(current.Mid, current.Core, .3f), 1.2f);
                    lp.meanFreePath = Mathf.Lerp(4000f, current.Dust ? 1500f : 700f, k);
                    localFog.parameters = lp;
                }
            }
            if (snap) return;
            // lightning in nebulae
            boltAge += dt;
            flash = Mathf.Max(0, flash - dt * 4f);
            if (current != null && !current.Dust && k > .2f)
            {
                nextBolt -= dt * k;
                if (nextBolt <= 0) { Strike(cam, current); nextBolt = 1.5f + (float)jitter.NextDouble() * 5f; }
            }
            float life = .45f, x = boltAge / life;
            float flick = x < 1 ? (x < .15f ? 1 : x < .3f ? .25f : x < .45f ? .9f : (1 - x) * 1.2f) : 0;
            var bm = bolt.GetComponent<MeshRenderer>().sharedMaterial;
            bm.SetFloat("_Intensity", flick * 6f);
            boltGlowMat.SetFloat("_Intensity", flick * 3f);
            bolt.gameObject.SetActive(flick > 0); boltGlow.gameObject.SetActive(flick > 0);
            if (x < .2f) flash = Mathf.Max(flash, flick);
        }

        void Strike(Camera cam, NebulaCloud c)
        {
            var rnd = jitter;
            var dir = Random.onUnitSphere; if (rnd.NextDouble() < .6) dir = (cam.transform.forward + dir * .7f).normalized;
            float dist = Mathf.Lerp(500, 2600, (float)rnd.NextDouble());
            var p = cam.transform.position + dir * dist;
            float size = Mathf.Lerp(250, 900, (float)rnd.NextDouble());
            var mr = bolt.GetComponent<MeshRenderer>(); mr.sharedMaterial = boltMats[rnd.Next(3)];
            mr.sharedMaterial.SetColor("_Tint", Color.Lerp(new Color(.85f, .8f, 1f), c.Core, .35f));
            var f = bolt.GetComponent<MeshFilter>().sharedMesh;
            SpriteKit.Build(new[] { new SpriteDef { Size = size, Color = Color.white, Rotation = (float)(rnd.NextDouble() - .5) * 1.2f, Cell = -1 } }, f);
            bolt.position = p; boltGlow.position = p;
            var g = boltGlow.GetComponent<MeshFilter>().sharedMesh;
            SpriteKit.Build(new[] { new SpriteDef { Size = size * 1.4f, Color = Color.Lerp(c.Core, Color.white, .5f), Cell = -1 } }, g);
            boltAge = 0;
            Lightning?.Invoke(p);
        }

        /// <summary>Tileable billowing 3D noise for the volumetric fog mask (all channels equal).</summary>
        static Texture3D NoiseVolume(Rng r, int n)
        {
            var nz = new Noise(r); var px = new Color32[n * n * n]; float k = 4f / n;
            for (int z = 0; z < n; z++)
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        // blend the sample with its wrapped copies so the volume tiles seamlessly
                        float fx = x / (float)n, fy = y / (float)n, fz = z / (float)n;
                        float a = nz.Fbm(x * k, y * k, z * k, 4), b = nz.Fbm((x - n) * k, y * k, z * k, 4);
                        float c = nz.Fbm(x * k, (y - n) * k, z * k, 4), d = nz.Fbm(x * k, y * k, (z - n) * k, 4);
                        float v = Mathf.Lerp(a, b, fx) * .5f + Mathf.Lerp(a, c, fy) * .25f + Mathf.Lerp(a, d, fz) * .25f;
                        v = Mathf.Clamp01((v + .15f) * 2.2f); v *= v;
                        byte bv = (byte)(v * 255); px[(z * n + y) * n + x] = new Color32(bv, bv, bv, bv);
                    }
            var t = new Texture3D(n, n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            t.SetPixels32(px); t.Apply(false, true);
            return t;
        }

        static void Wrap(List<SpriteDef> list, Vector3 cp, float box, Mesh mesh)
        {
            // positions are kept in world space, shown relative to the camera-following root
            var verts = new Vector3[list.Count * 4];
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i]; var p = s.Pos - cp;
                p.x = Mathf.Repeat(p.x + box, box * 2) - box;
                p.y = Mathf.Repeat(p.y + box, box * 2) - box;
                p.z = Mathf.Repeat(p.z + box, box * 2) - box;
                s.Pos = cp + p; list[i] = s;
                verts[i * 4] = verts[i * 4 + 1] = verts[i * 4 + 2] = verts[i * 4 + 3] = p;
            }
            mesh.vertices = verts;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * box * 4);
        }
    }
}
