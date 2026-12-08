// Builds the star system scene from the seed: painted nebula sky, star, planets with atmospheres,
// clouds and rings, moons, and an instanced asteroid belt. Also owns lighting and post-processing.
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Starfall.Core;
using Starfall.Gen;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Starfall.World
{
    public sealed class Body
    {
        public string Name; public Transform T; public float Radius, SurfaceG; public bool IsStar; public PlanetInfo Planet;
        public Vector3 Center => T.position;
        public Vector3 GravityAt(Vector3 p) { var d = Center - p; float r = Mathf.Max(d.magnitude, Radius); return d / r * SurfaceG * (Radius / r) * (Radius / r); }
    }

    public sealed class Universe : MonoBehaviour
    {
        public static Universe Instance { get; private set; }
        public StarSystem Sys { get; private set; }
        public PortLayout Port { get; private set; }
        public readonly List<Body> Bodies = new();
        public bool Ready { get; private set; }
        public float Progress { get; private set; }
        public string Status { get; private set; } = "";

        Transform root; Light sun, fill, camFill; Volume volume; Cubemap sky; ColorAdjustments grade; IndirectLightingController indirect;
        readonly List<(Material mat, Transform planet)> atmospheres = new();
        readonly List<(Material mat, Transform planet, float radius, MeshRenderer mr)> cloudLayers = new();
        readonly List<(Material mat, Transform planet, float radius)> ringLayers = new();
        readonly List<(Transform t, float size)> billboards = new();
        Mesh rockMesh; Material rockMat; readonly List<Matrix4x4[]> rockBatches = new();

        void Awake() { Instance = this; FloatingOrigin.Shifted += OnOriginShift; }
        void OnDestroy() { FloatingOrigin.Shifted -= OnOriginShift; }
        void OnOriginShift(Vector3 d)
        {
            Port?.Shift(d);
            // instanced asteroid matrices hold world positions
            foreach (var batch in rockBatches)
                for (int i = 0; i < batch.Length; i++) { var m = batch[i]; m.m03 -= d.x; m.m13 -= d.y; m.m23 -= d.z; batch[i] = m; }
        }

        /// <summary>The star of this system (null before the system is built).</summary>
        public Body Star => Bodies.Find(b => b.IsStar);
        /// <summary>Heat zone around the star: starts at this many star radii from its centre.</summary>
        public const float HeatZone = 3f;
        /// <summary>0 outside the heat zone, rising to 1 at the star's surface (above 1 inside it).</summary>
        public float HeatAt(Vector3 p)
        {
            var s = Star; if (s == null) return 0;
            float d = Vector3.Distance(p, s.Center) / s.Radius;
            if (d >= HeatZone) return 0;
            return d <= 1 ? 1 + (1 - d) : (HeatZone - d) / (HeatZone - 1);
        }
        /// <summary>Planet-local unit direction from a body's centre toward the star: the middle of its day side.</summary>
        public Vector3 SunwardLocal(Body b) { var s = Star; if (s == null || b == null) return Vector3.up; return b.T.InverseTransformDirection((s.Center - b.Center).normalized); }
        public bool InsideStar(Vector3 p, float margin = 0) { var s = Star; return s != null && Vector3.Distance(p, s.Center) < s.Radius + margin; }

        public Vector3 HomeSpawn(int i)
        {
            var home = Bodies.Find(b => b.Planet != null && b.Planet.Index == Sys.HomePlanet);
            var dir = new Vector3(Mathf.Cos(i * .9f + .3f), .25f, Mathf.Sin(i * .9f + .3f)).normalized;
            return home.Center + dir * (home.Radius * 1.6f + 120);
        }

        public IEnumerator Build(string seed)
        {
            Ready = false; Clear();
            Sys = SystemGenerator.Generate(seed);
            root = new GameObject("Sistema " + Sys.Name).transform;
            if (Application.isBatchMode) { BuildHeadless(); Ready = true; Progress = 1; yield break; }
            Status = "A pintar a nebulosa…"; Progress = .02f;
            const int skySize = 1024;
            var skyTask = Task.Run(() => TextureGen.SkyFacesSync(Sys, skySize));
            TextureGen.LoadCloudMap();   // main thread: the workers sample it
            var planetTasks = new List<Task<PlanetPixels>>();
            foreach (var p in Sys.Planets) { var pp = p; planetTasks.Add(Task.Run(() => TextureGen.PlanetSync(seed, pp, pp.Type == PlanetType.Gasoso ? 2048 : 1024))); }
            while (!skyTask.IsCompleted) { yield return null; }
            if (skyTask.IsFaulted) Debug.LogException(skyTask.Exception);
            sky = TextureGen.UploadCube(skyTask.Result, skySize);
            SetupLighting();
            Progress = .3f;

            // star
            float WS = Config.WorldScale;
            var star = new GameObject("Estrela").transform; star.SetParent(root, false);
            var starR = Sys.Star.Radius * WS;
            Renderable(star, MeshGen.Sphere(starR, 64, 40), Mats.Glow(Sys.Star.Color * 10f));
            var corona = new GameObject("Coroa").transform; corona.SetParent(star, false);
            Renderable(corona, MeshGen.Quad(1), Mats.Glow(Sys.Star.Color * 1.5f, TextureGen.Radial(Color.white, new Color(Sys.Star.Color.r, Sys.Star.Color.g, Sys.Star.Color.b, .7f), .2f)));
            billboards.Add((corona, starR * 7));
            Bodies.Add(new Body { Name = Sys.Name + " (estrela)", T = star, Radius = starR, SurfaceG = 30, IsStar = true });

            for (int i = 0; i < Sys.Planets.Count; i++)
            {
                var P = Sys.Planets[i];
                Status = $"A gerar {P.Name}…"; Progress = .3f + .55f * i / Sys.Planets.Count;
                while (!planetTasks[i].IsCompleted) yield return null;
                if (planetTasks[i].IsFaulted) { Debug.LogException(planetTasks[i].Exception); continue; }
                var px = planetTasks[i].Result;
                BuildPlanet(P, px);
                yield return null;
            }

            Status = "A espalhar o cinturão de asteroides…"; Progress = .9f;
            BuildBelt();
            Status = "A erguer o porto…"; Progress = .95f; yield return null;
            Port = PortLayout.Compute(Sys);
            PortBuilder.Build(Port, root);
            SpaceDressing.Build(Sys, root, starR);
            AtmosphereSky.Create(root);
            Ready = true; Progress = 1; Status = "Pronto";
        }

        void BuildPlanet(PlanetInfo P, PlanetPixels px)
        {
            float WS = Config.WorldScale, R = P.Radius * WS;
            var T = SystemGenerator.Types[P.Type];
            var g = new GameObject(P.Name).transform; g.SetParent(root, false);
            g.position = P.PositionAt(0) * WS;
            var surface = new GameObject("Superfície").transform; surface.SetParent(g, false); surface.localRotation = Quaternion.Euler(0, 0, P.Tilt * Mathf.Rad2Deg);
            var mat = Mats.Lit(Color.white, .5f, 0, TextureGen.Upload(px.Albedo, px.W, px.H, true));
            Mats.SetMask(mat, TextureGen.Upload(px.Mask, px.W, px.H, false));
            if (px.Emissive != null) Mats.SetEmissive(mat, Color.white * 3f, TextureGen.Upload(px.Emissive, px.W, px.H, true));
            Renderable(surface, MeshGen.Sphere(R, 160, 96), mat);
            var body = new Body { Name = P.Name, T = g, Radius = R, SurfaceG = 9.8f * P.Gravity * .6f, Planet = P };
            PlanetTerrain.Register(body, Sys.Seed, P, surface.localRotation);
            PlanetLod.Attach(body, mat, surface.GetComponent<MeshRenderer>());
            if (px.Clouds != null)
            {
                var c = new GameObject("Nuvens").transform; c.SetParent(surface, false);
                var cm = Mats.LitTransparent(Color.white, TextureGen.Upload(px.Clouds, px.W, px.H, true), .1f);
                Renderable(c, MeshGen.Sphere(R * 1.045f, 128, 80), cm);   // above the highest terrain (relief ≤ 1.5% + ridges)
                cloudLayers.Add((cm, g, R, c.GetComponent<MeshRenderer>()));
            }
            if (T.HasAtmo)
            {
                var a = new GameObject("Atmosfera").transform; a.SetParent(g, false);
                var am = Mats.Atmosphere(T.Atmo, 1.8f);
                if (am != null) { Renderable(a, MeshGen.Sphere(R * 1.15f, 96, 64), am); atmospheres.Add((am, g)); }   // Atmosphere.shader assumes shell = 1.15 R
                else
                {
                    Renderable(a, MeshGen.Quad(1), Mats.Glow(T.Atmo * 1.2f, TextureGen.Radial(new Color(1, 1, 1, 0), new Color(1, 1, 1, .6f), .9f)));
                    billboards.Add((a, R * 2.3f));
                }
            }
            if (P.Rings)
            {
                var rr = Rng.Stream(Sys.Seed, "rings" + P.Index);
                float inner = R * 1.4f, outer = R * rr.Range(2.1f, 2.7f);
                // dusty ice rings: a few broad bands with soft gaps and fine ringlets, pale gold to rose, more
                // transparent at the edges (no per-pixel noise, which read as wood grain)
                const int RW = 1024;
                var strip = new Color32[RW * 4];
                float f1 = rr.Range(5, 9), f2 = rr.Range(23, 41), f3 = rr.Range(90, 140), ph1 = rr.Range(0, 6.3f), ph2 = rr.Range(0, 6.3f);
                float gapAt = rr.Range(.55f, .7f), gapW = rr.Range(.02f, .04f);
                var tintA = new Color(.95f, .86f, .7f); var tintB = new Color(.86f, .7f, .66f); var tintC = new Color(.78f, .8f, .86f);
                for (int x = 0; x < RW; x++)
                {
                    float t = x / (RW - 1f);
                    float broad = .55f + .3f * Mathf.Sin(t * f1 + ph1) + .15f * Mathf.Sin(t * f2 + ph2);
                    float fine = .8f + .2f * Mathf.Sin(t * f3);
                    float edge = Mathf.SmoothStep(0, 1, t / .08f) * Mathf.SmoothStep(0, 1, (1 - t) / .15f);
                    float gap = 1 - .9f * Mathf.Exp(-Mathf.Pow((t - gapAt) / gapW, 2));
                    float alpha = Mathf.Clamp01(broad * fine * edge * gap) * .85f;
                    var col = Color.Lerp(Color.Lerp(tintA, tintB, Mathf.Sin(t * f2 * .5f) * .5f + .5f), tintC, t * .5f);
                    var c32 = new Color32((byte)(col.r * 255), (byte)(col.g * 255), (byte)(col.b * 255), (byte)(alpha * 255));
                    for (int y = 0; y < 4; y++) strip[y * RW + x] = c32;
                }
                var ring = new GameObject("Anéis").transform; ring.SetParent(g, false); ring.localRotation = Quaternion.Euler(0, 0, P.Tilt * Mathf.Rad2Deg);
                var rm = Mats.LitTransparent(Color.white, TextureGen.Upload(strip, RW, 4, true, TextureWrapMode.Clamp), .1f);
                rm.SetFloat("_DoubleSidedEnable", 1); HDMaterial.ValidateMaterial(rm);
                Renderable(ring, MeshGen.Ring(inner, outer), rm);
                ringLayers.Add((rm, g, R));
            }
            for (int m = 0; m < P.Moons; m++)
            {
                var mr = Rng.Stream(Sys.Seed, $"moon{P.Index}-{m}");
                var moon = new GameObject("Lua").transform; moon.SetParent(g, false);
                float d = R * mr.Range(3, 5.5f), ph = mr.Range(0, 6.28f);
                moon.localPosition = new Vector3(Mathf.Cos(ph) * d, Mathf.Sin(ph) * d * .15f, Mathf.Sin(ph) * d);
                float mrR = R * mr.Range(.12f, .22f);
                Renderable(moon, MeshGen.Sphere(mrR, 48, 32), Mats.Lit(Color.HSVToRGB(mr.Range(.05f, .12f), .15f, mr.Range(.35f, .6f)), .1f));
                Bodies.Add(new Body { Name = "Lua de " + P.Name, T = moon, Radius = mrR, SurfaceG = 1.6f });
            }
            Bodies.Add(body);
        }

        // dedicated server: only the bodies that matter for gravity and collisions
        void BuildHeadless()
        {
            Port = PortLayout.Compute(Sys);
            float WS = Config.WorldScale;
            var star = new GameObject("Estrela").transform; star.SetParent(root, false);
            Bodies.Add(new Body { Name = Sys.Name + " (estrela)", T = star, Radius = Sys.Star.Radius * WS, SurfaceG = 30, IsStar = true });
            foreach (var P in Sys.Planets)
            {
                var g = new GameObject(P.Name).transform; g.SetParent(root, false); g.position = P.PositionAt(0) * WS;
                var body = new Body { Name = P.Name, T = g, Radius = P.Radius * WS, SurfaceG = 9.8f * P.Gravity * .6f, Planet = P };
                PlanetTerrain.Register(body, Sys.Seed, P, Quaternion.Euler(0, 0, P.Tilt * Mathf.Rad2Deg));
                Bodies.Add(body);
            }
        }

        void BuildBelt()
        {
            float WS = Config.WorldScale;
            var br = Rng.Stream(Sys.Seed, "belt");
            rockMesh = MeshGen.Sphere(1, 7, 5);
            var v = rockMesh.vertices; var nz = new Noise(br);
            for (int i = 0; i < v.Length; i++) v[i] *= 1 + nz.Sample(v[i].x * 2, v[i].y * 2, v[i].z * 2) * .45f;
            rockMesh.vertices = v; rockMesh.RecalculateNormals(); rockMesh.RecalculateBounds();
            rockMat = Mats.Lit(new Color(.54f, .48f, .42f), .08f); rockMat.enableInstancing = true;
            const int count = 3000; var batch = new List<Matrix4x4>();
            for (int i = 0; i < count; i++)
            {
                float a = br.Next() * Mathf.PI * 2, d = br.Range(Sys.BeltInner, Sys.BeltOuter) * WS;
                var pos = new Vector3(Mathf.Cos(a) * d, br.Range(-60, 60) * WS, Mathf.Sin(a) * d);
                float sz = (2 + Mathf.Pow(br.Next(), 3) * 22) * WS * .6f;
                batch.Add(Matrix4x4.TRS(pos, Quaternion.Euler(br.Next() * 360, br.Next() * 360, br.Next() * 360), new Vector3(sz, sz * br.Range(.5f, 1), sz * br.Range(.6f, 1))));
                if (batch.Count == 1023) { rockBatches.Add(batch.ToArray()); batch.Clear(); }
            }
            if (batch.Count > 0) rockBatches.Add(batch.ToArray());
        }

        static void Renderable(Transform t, Mesh mesh, Material mat)
        {
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = t.gameObject.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            // transparent shells (clouds, rings, glows) would cast solid shadow-map shadows: a 50 km ring or cloud
            // sphere then blacks out the ground under it
            if (mat && (mat.renderQueue >= 2501 || (mat.HasProperty("_SurfaceType") && mat.GetFloat("_SurfaceType") > .5f))) r.shadowCastingMode = ShadowCastingMode.Off;
        }

        void SetupLighting()
        {
            var lgo = new GameObject("Luz da estrela"); lgo.transform.SetParent(root, false);
            sun = lgo.AddComponent<Light>(); sun.type = LightType.Directional;
            if (!lgo.TryGetComponent<HDAdditionalLightData>(out _)) lgo.AddComponent<HDAdditionalLightData>();
            sun.color = Color.Lerp(Sys.Star.Color, Color.white, .35f);
            sun.intensity = 4f; // lux, with the fixed exposure below
            sun.shadows = LightShadows.Soft;
            // painted-film fill: a soft shadowless bounce from the nebulae opposite the star, so the shadow side of
            // hulls and the port reads as warm violet-amber instead of black
            var fgo = new GameObject("Luz de preenchimento"); fgo.transform.SetParent(root, false);
            fill = fgo.AddComponent<Light>(); fill.type = LightType.Directional;
            if (!fgo.TryGetComponent<HDAdditionalLightData>(out var fd)) fd = fgo.AddComponent<HDAdditionalLightData>(); fd.affectsVolumetric = false;
            fill.color = new Color(.62f, .5f, .78f); fill.intensity = .5f; fill.shadows = LightShadows.None;
            // and a soft warm light that travels with the camera (a film "eye light"): ships and decks near the
            // viewer never go black, while planets kilometres away keep a hard day/night terminator
            var cgo = new GameObject("Luz da câmara"); cgo.transform.SetParent(root, false);
            camFill = cgo.AddComponent<Light>(); camFill.type = LightType.Point;
            if (!cgo.TryGetComponent<HDAdditionalLightData>(out var cd)) cd = cgo.AddComponent<HDAdditionalLightData>(); cd.affectsVolumetric = false;
            camFill.color = new Color(1f, .82f, .62f); camFill.intensity = 45000f; camFill.range = 450f; camFill.shadows = LightShadows.None; camFill.enabled = false;   // no camera light (Pedro): ships use their own lamps

            var vgo = new GameObject("Volume pintado"); vgo.transform.SetParent(root, false);
            volume = vgo.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 50;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>(); volume.sharedProfile = prof;
            var ve = prof.Add<VisualEnvironment>(true); ve.skyType.Override((int)SkyType.HDRI); ve.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            var hd = prof.Add<HDRISky>(true); hd.hdriSky.Override(sky); hd.exposure.Override(0f); hd.multiplier.Override(1f);
            var ex = prof.Add<Exposure>(true); ex.mode.Override(ExposureMode.Fixed); ex.fixedExposure.Override(0f);
            var fog = prof.Add<Fog>(true); fog.enabled.Override(false);
            var il = indirect = prof.Add<IndirectLightingController>(true); il.indirectDiffuseLightingMultiplier.Override(3f); il.reflectionLightingMultiplier.Override(1.6f);
            var shadows = prof.Add<HDShadowSettings>(true); shadows.maxShadowDistance.Override(600f);
            // painterly grade: warm golden highlights, violet shadows, soft glow
            var bloom = prof.Add<Bloom>(true); bloom.intensity.Override(.06f); bloom.scatter.Override(.45f); bloom.threshold.Override(3f);
            var tm = prof.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
            var ca = grade = prof.Add<ColorAdjustments>(true); ca.saturation.Override(14f); ca.contrast.Override(6f); ca.postExposure.Override(-.15f);
            var st = prof.Add<SplitToning>(true); st.shadows.Override(new Color(.38f, .4f, .62f)); st.highlights.Override(new Color(1f, .78f, .46f)); st.balance.Override(10f);
            var vg = prof.Add<Vignette>(true); vg.intensity.Override(.28f); vg.smoothness.Override(.5f);
            // shadows, AO, reflections, light balance, warm/cool grade and the painted full-screen pass (World/CinematicLook.cs)
            CinematicLook.Apply(root, prof, sun, fill);
        }

        public void Clear()
        {
            Ready = false;
            if (root) Destroy(root.gameObject);
            PlanetTerrain.Clear(); Starfall.Explore.SurfaceQuery.Height = PlanetTerrain.Height;
            Bodies.Clear(); atmospheres.Clear(); cloudLayers.Clear(); ringLayers.Clear(); billboards.Clear(); rockBatches.Clear();
        }

        void LateUpdate()
        {
            if (!Ready) return;
            var cam = Camera.main; if (!cam) return;
            var cp = cam.transform.position;
            // point the sun from the star toward whoever is looking (the star moves with the floating origin)
            var sc = Star != null ? Star.Center : Vector3.zero;
            var fromStar = cp - sc;
            var sunDir = fromStar.sqrMagnitude > 1 ? fromStar.normalized : Vector3.forward;
            if (sun) sun.transform.rotation = Quaternion.LookRotation(sunDir);
            if (camFill) camFill.transform.position = cp + sunDir * 25f + cam.transform.up * 12f;
            foreach (var (mat, planet) in atmospheres) mat.SetVector("_SunDir", -(planet.position - sc).normalized);
            // on a planet's day side the sky dome, bright ground and the space-tuned fill lights add up to a washed-out
            // frame: pull exposure and the indirect boost down there (space keeps its own grade)
            if (grade != null && indirect != null)
            {
                float dayAir = 0; var skyUp = Vector3.up;
                var nb = Nearest(cp, out float nalt);
                if (nb != null && !nb.IsStar && nb.Planet != null && nalt < nb.Radius * .3f)
                {
                    var nup = (cp - nb.Center).normalized;
                    float day = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.1f, .35f, Vector3.Dot(nup, -sunDir)));
                    dayAir = day * (1 - Mathf.SmoothStep(0, 1, nalt / (nb.Radius * .3f)));
                    skyUp = nup;
                }
                // fill/sky light and the camera light belong to CinematicLook (ships: own lamps + nearest star only)
                grade.postExposure.value = Mathf.Lerp(-.15f, -.45f, dayAir);
                grade.contrast.value = Mathf.Lerp(6f, 16f, dayAir);
                indirect.indirectDiffuseLightingMultiplier.value = Mathf.Lerp(3f, 1.4f, dayAir);
            }
            // the cloud shell is a painted sphere: from close by it would be a flat blurry sheet, so it thins out as the
            // camera comes down to it and is gone below it (the sky dome takes over down there)
            foreach (var (mat, planet, radius, mr) in cloudLayers)
            {
                if (!mr) continue;
                float shell = radius * .045f, alt = Vector3.Distance(cp, planet.position) - radius * 1.045f;
                float a = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(shell * .3f, shell * 9f, alt)) * Mathf.Lerp(.55f, .9f, Mathf.InverseLerp(shell * 9f, shell * 40f, alt));
                mr.enabled = a > .02f;
                if (mr.enabled) mat.SetColor("_BaseColor", new Color(1, 1, 1, a));
            }
            // rings seen from the ground or low air are an edge-on line across the sky: keep them faint down there
            foreach (var (rmat, planet, radius) in ringLayers)
            {
                if (!rmat) continue;
                float alt = Vector3.Distance(cp, planet.position) - radius;
                rmat.SetColor("_BaseColor", new Color(1, 1, 1, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(radius * .03f, radius * .3f, alt))));
            }
            foreach (var (t, size) in billboards) { t.rotation = Quaternion.LookRotation(t.position - cp); t.localScale = Vector3.one * size; }
            var rp = new RenderParams(rockMat) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true, worldBounds = new Bounds(sc, Vector3.one * 1e8f) };
            foreach (var b in rockBatches) Graphics.RenderMeshInstanced(rp, rockMesh, 0, b);
        }

        public Body Nearest(Vector3 p, out float surfaceDist)
        {
            Body best = null; surfaceDist = float.MaxValue;
            foreach (var b in Bodies) { float d = Vector3.Distance(b.Center, p) - b.Radius; if (d < surfaceDist) { surfaceDist = d; best = b; } }
            return best;
        }
        public Vector3 Gravity(Vector3 p) { var g = Vector3.zero; foreach (var b in Bodies) g += b.GravityAt(p); return g; }
    }
}
