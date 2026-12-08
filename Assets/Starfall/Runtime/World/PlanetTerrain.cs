// Planet terrain: one height function per rocky planet (the same noise that paints its albedo map, so continents,
// seas and mountains line up with the texture) and a cube-sphere quadtree of mesh chunks around the camera, so a
// planet that is a smooth ball from orbit turns into hills, ridges and coastlines as you come down to land.
//  - Height(body, dir): metres from the planet centre to the ground along a planet-local unit direction. It is the
//    ground for pirates, ships and the exploration module (it replaces SurfaceQuery.Height).
//  - The quadtree only runs on clients, only for the nearest planet, and only within a few radii of it; the base
//    sphere is hidden while the terrain is shown. Chunk vertices are built on worker threads.
using System.Collections.Generic;
using System.Threading.Tasks;
using Starfall.Core;
using Starfall.Gen;
using UnityEngine;

namespace Starfall.World
{
    public static class PlanetTerrain
    {
        sealed class Gen
        {
            public Noise N, N2, D; public float R, Sea, Relief; public bool Flat; public Quaternion ToSurface;
            public (float, Vector3)[] Pal; public float Hk; public PlanetType Type;
        }
        static readonly Dictionary<Body, Gen> gens = new();

        public static void Clear() { gens.Clear(); PlanetLod.ClearAll(); }

        /// <summary>Called by Universe for every planet (headless too: servers need the same ground).</summary>
        public static void Register(Body b, string seed, PlanetInfo P, Quaternion surfaceTilt)
        {
            var T = SystemGenerator.Types[P.Type];
            gens[b] = new Gen
            {
                N = new Noise(Rng.Stream(seed, "pnoise" + P.Index)),
                N2 = new Noise(Rng.Stream(seed, "pnoise2" + P.Index)),
                D = new Noise(Rng.Stream(seed, "pdetail" + P.Index)),
                R = b.Radius, Sea = T.Sea, Flat = P.Type == PlanetType.Gasoso,
                Relief = Mathf.Clamp(b.Radius * .015f, 40f, 1400f),
                ToSurface = Quaternion.Inverse(surfaceTilt),
                Pal = TextureGen.Palette(P.Type), Hk = 1 + P.Hue * .12f, Type = P.Type,
            };
        }

        public static bool Has(Body b) => b != null && gens.TryGetValue(b, out var g) && !g.Flat;

        /// <summary>Distance from the planet centre to the ground along a planet-local unit direction.</summary>
        public static float Height(Body b, Vector3 dir)
        {
            if (b == null) return 0;
            if (!gens.TryGetValue(b, out var g) || g.Flat) return b.Radius;
            return Sample(g, (g.ToSurface * dir).normalized);
        }

        /// <summary>True where the ground is open sea (flat water at the planet radius): no trees, ruins or loot there.</summary>
        public static bool IsSea(Body b, Vector3 dir) => Has(b) && Height(b, dir) <= b.Radius + .01f;

        /// <summary>What a walker or a hull rests on: the ground, or the water surface (the radius) over the sea.</summary>
        public static float FloorUnder(Body b, Vector3 world, float draught = 0) => Mathf.Max(GroundUnder(b, world), b.Radius - draught);

        /// <summary>Ground distance under a world position (from the planet centre).</summary>
        /// <summary>Ground under a world position as drawn: on the client the terrain LOD mesh (a coarse chunk can sit tens of
        /// metres above a valley floor until it refines, and walkers/ships/cameras must follow what is on screen);
        /// the sampled height where no mesh is shown (servers, far away).</summary>
        public static float GroundUnder(Body b, Vector3 world)
        {
            var dir = b.T.InverseTransformDirection((world - b.Center).normalized);
            return PlanetLod.RenderedHeight(b, dir, out float h) ? h : Height(b, dir);
        }

        // d is in the textured (tilted) surface frame, matching TextureGen.PlanetSync
        static float Sample(Gen g, Vector3 d)
        {
            float h = g.N.Fbm(d.x * 1.8f, d.y * 1.8f, d.z * 1.8f, 7) * .9f + .5f;
            h += Mathf.Abs(g.N2.Fbm(d.x * 5, d.y * 5, d.z * 5, 4)) * .15f - .07f;
            // under the sea: a real seabed that shelves from the shoreline down to 60 m, so the water shader gets depth
            // for shallow colour and shore foam (IsSea stays true: anything at or below the radius is sea)
            // The noise is almost flat at the coast (a 60 m drop took ~15 km), so a coarse LOD chunk next to a fine one could
            // flip whole triangles between wet and dry and the coastline followed chunk edges. A small bank (dry land starts
            // .5 m above the water, the seabed 1 m below it) gives every LOD the same sign on each side of the shore.
            // The bank is a smooth ~50 m ramp (not a step), so the waterline curves through triangles instead of stair-stepping
            // along the grid.
            // the coast itself wiggles: near the waterline, fine noise (coves ~1 km, ripples ~150 m) moves the shoreline so
            // it never runs as a straight line across a flat mesh triangle
            float nearCoast = 1 - Mathf.Clamp01(Mathf.Abs(h - g.Sea) / 4e-3f);
            if (nearCoast > 0)
            {
                float kc1 = g.R / 900f, kc2 = g.R / 150f;
                h += (g.D.Fbm(d.x * kc1 + 11.3f, d.y * kc1, d.z * kc1, 3) * 1.6e-3f + g.N2.Fbm(d.x * kc2, d.y * kc2 + 5.7f, d.z * kc2, 2) * 5e-4f) * nearCoast;
            }
            float bank = Mathf.Clamp01((h - g.Sea) / 5e-4f * .5f + .5f); bank = bank * bank * (3 - 2 * bank);
            if (h < g.Sea) return g.R + Mathf.Lerp(-1f, .5f, bank) - Mathf.Min(59f, (g.Sea - h) * 3000f);
            float land = Mathf.Max(0, h - g.Sea) / Mathf.Max(.05f, 1 - g.Sea);
            float shore = Mathf.Clamp01(land * 12f);
            float hills = Mathf.Pow(land, 1.3f) * g.Relief;
            // ridged mountains on high ground, rolling detail everywhere on land
            float k1 = g.R / 420f, k2 = g.R / 70f;
            float ridge = 1 - Mathf.Abs(g.D.Fbm(d.x * k1 * .35f, d.y * k1 * .35f, d.z * k1 * .35f, 4));
            hills += ridge * ridge * Mathf.Clamp01(land * 2.5f - .3f) * g.Relief * .45f;
            // inland drama (concept art: mesas, cliffs and rock spires): steep-sided plateaus a few km across, and rare
            // needle spires ~400 m wide rising up to half the relief, both kept off the coast
            float inland = Mathf.Clamp01(land * 4f - .4f);
            float mesaN = g.N2.Fbm(d.x * k1 * .12f + 7.1f, d.y * k1 * .12f, d.z * k1 * .12f, 3);
            float mesa = Mathf.Clamp01((mesaN - .18f) / .04f); mesa = mesa * mesa * (3 - 2 * mesa);
            hills += mesa * inland * g.Relief * .3f;
            // spires sit on the rare high peaks of a fine noise (point-like maxima, not ridge lines)
            float spN = g.N.Fbm(d.x * k1 * 1.1f + 3.3f, d.y * k1 * 1.1f, d.z * k1 * 1.1f, 2);
            hills += Mathf.Pow(Mathf.Max(0, spN - .3f) / .4f, 3f) * inland * g.Relief * .5f;
            float detail = g.D.Fbm(d.x * k1, d.y * k1, d.z * k1, 4) * 14f + g.D.Fbm(d.x * k2, d.y * k2, d.z * k2, 3) * 2.2f;
            // dunes: the dry beach climbs a few metres within ~100 m of the water instead of staying a flat sheet at +.5 m
            float dune = Mathf.Clamp01(land * 150f); dune = dune * dune * (3 - 2 * dune);
            return g.R + Mathf.Lerp(-1f, .5f, bank) + dune * 3f + hills + detail * shore;
        }

        /// <summary>Ground colour (0..1 linear-ish sRGB values as the planet texture uses), smoothness and lava glow
        /// at a planet-local direction: the same recipe as TextureGen.PlanetSync, plus close-up variation and rock on
        /// steep slopes (slope = 1 - dot(normal, up)). Used to paint the terrain chunks at far higher resolution.</summary>
        /// blend = weights of the close-up ground layers (HDRP LayeredLit layer mask): R grass, G rock, B sand, A 1 (painted base).
        internal static void Paint(Body b, Vector3 dir, float slope, out Color32 albedo, out Color32 mask, out Color32 glow, out Color32 blend)
        {
            albedo = new Color32(128, 128, 128, 255); mask = new Color32(0, 255, 0, 30); glow = new Color32(0, 0, 0, 255); blend = new Color32(0, 0, 0, 255);
            if (!gens.TryGetValue(b, out var g) || g.Flat) return;
            var d = (g.ToSurface * dir).normalized; float dx = d.x, dy = d.y, dz = d.z;
            float h = g.N.Fbm(dx * 1.8f, dy * 1.8f, dz * 1.8f, 7) * .9f + .5f;
            h += Mathf.Abs(g.N2.Fbm(dx * 5, dy * 5, dz * 5, 4)) * .15f - .07f;
            float hTex = h;
            if (g.Type == PlanetType.Desertico) hTex += Mathf.Sin(dx * 40 + g.N2.Sample(dx * 6, dy * 6, dz * 6) * 8) * .025f;
            var c = TextureGen.Ramp(g.Pal, hTex);
            bool water = h < g.Sea;
            float polar = Mathf.Abs(dy) + g.N2.Sample(dx * 8, dy * 8, dz * 8) * .08f;
            bool ice = (g.Type == PlanetType.Verdejante || g.Type == PlanetType.Oceanico) && polar > .82f;
            if (ice) c = new Vector3(240, 245, 250);
            float smooth = water ? .88f : .12f;
            float v = 0, rockW = 0, sandW = 0, grassW = 0;
            if (!water)
            {
                // close-up variation: patches of lighter/darker ground and a slight hue wander
                float k = g.R / 60f, k2 = g.R / 9f;
                v = g.D.Fbm(dx * k, dy * k, dz * k, 3) * .22f + g.D.Fbm(dx * k2 + 9, dy * k2, dz * k2, 2) * .08f;
                c *= 1 + v;
                c = new Vector3(c.x * (1 + v * .3f), c.y, c.z * (1 - v * .3f));
                // bare rock on steep slopes (not on ice), darker in crevices
                if (!ice && g.Type != PlanetType.Gelado)
                {
                    float rock = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.07f, .22f, slope + v * .1f));
                    var rc = new Vector3(118, 104, 92) * (.85f + v);
                    c = Vector3.Lerp(c, rc, rock); smooth = Mathf.Lerp(smooth, .22f, rock);
                    rockW = rock;
                }
                else { float rock = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.3f, .5f, slope)); if (ice) c = Vector3.Lerp(c, new Vector3(150, 160, 175), rock); rockW = rock; }
                // close-up ground layers: sandy beaches near the water, grass on lush worlds, rock by planet type
                if (!ice)
                {
                    float land = Mathf.Max(0, h - g.Sea) / Mathf.Max(.05f, 1 - g.Sea);
                    // the coast is very flat: forest-meshy3 still showed sand 150 m inland at a band of .0016, so keep it very thin
                    float beach = 1 - Smooth01(Mathf.InverseLerp(.00004f, .0003f, land + v * .0004f));
                    switch (g.Type)
                    {
                        case PlanetType.Verdejante: case PlanetType.Oceanico:
                            sandW = beach; grassW = Mathf.Clamp01(.6f + v * 3f) * (1 - beach); break;   // patchy: the painted ground shows between meadows
                        case PlanetType.Desertico: sandW = .9f; break;
                        case PlanetType.Rochoso: rockW = Mathf.Max(rockW, Mathf.Clamp01(.55f + v * 2)); break;
                        case PlanetType.Vulcanico: rockW = Mathf.Max(rockW, .75f); break;
                        case PlanetType.Exotico: sandW = beach * .8f; break;
                    }
                }
            }
            else
            {
                // shallows lighter and greener near the coast
                float shallow = Mathf.Clamp01(1 - (g.Sea - h) * 18f);
                c = Vector3.Lerp(c, c * 1.25f + new Vector3(0, 18, 14), shallow * .6f);
                if (g.Type != PlanetType.Vulcanico && g.Type != PlanetType.Gelado) sandW = Smooth01((shallow - .97f) / .03f) * .6f;   // sandy seabed only in the first metres of water (bright sand read as a white band)
            }
            c = new Vector3(c.x * g.Hk, c.y, c.z * (2 - g.Hk));
            byte B(float f) => (byte)Mathf.Clamp(Mathf.RoundToInt(f), 0, 255);
            albedo = new Color32(B(c.x), B(c.y), B(c.z), 255);
            mask = new Color32(0, 255, (byte)(water ? 0 : 255), B(smooth * 255));
            // LayeredLit gives the top layer priority (B, then G, then R, the base takes what is left)
            float bw = sandW * (1 - rockW);
            blend = new Color32(B(grassW * 255), B(rockW * 255), B(bw * 255), 255);
            if (g.Type == PlanetType.Vulcanico)
            {
                float crack = Mathf.Max(0, 1 - Mathf.Abs(g.N2.Fbm(dx * 4, dy * 4, dz * 4, 4)) * 9);
                glow = new Color32(B(255 * crack), B(90 * crack), B(20 * crack), 255);
            }
        }
        static float Smooth01(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }
        internal static bool Volcanic(Body b) => gens.TryGetValue(b, out var g) && g.Type == PlanetType.Vulcanico;

        internal static Vector3 SurfaceDir(Body b, Vector3 dir) => gens.TryGetValue(b, out var g) ? (g.ToSurface * dir).normalized : dir;
    }

    /// <summary>Client-side quadtree chunks for the planet the camera is closest to.</summary>
    public sealed class PlanetLod : MonoBehaviour
    {
        const int Res = 32;               // quads per chunk side
        const float SplitK = 2.4f;        // split while camera distance < SplitK * chunk size
        const float MinChunk = 28f;       // metres: smallest chunk edge
        const int BuildsPerFrame = 6;     // new worker jobs started per frame
        const int FinishPerFrame = 3;     // finished chunks turned into meshes/textures per frame (main-thread cost)
        static readonly int MaxInFlight = Mathf.Clamp(System.Environment.ProcessorCount - 2, 2, 8);
        static int inFlight;              // worker jobs running for all planets: never flood the thread pool
        int finished; readonly int[] faceOrder = new int[6];

        static readonly List<PlanetLod> all = new();
        public static void ClearAll() { foreach (var l in all) if (l) Destroy(l.gameObject); all.Clear(); }

        /// <summary>One line per planet for test logs: active/total chunks, base sphere state.</summary>
        public static string DebugInfo()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var l in all)
            {
                if (!l || l.body == null) continue;
                int on = 0, tot = 0; foreach (Transform c in l.holder) { tot++; if (c.gameObject.activeSelf) on++; }
                sb.Append($"{l.body.Name}: lod {(l.holder.gameObject.activeSelf ? "on" : "off")} chunks {on}/{tot} base {(l.baseSphere ? l.baseSphere.enabled.ToString() : "-")}; ");
            }
            return sb.ToString();
        }

        Body body; Material mat; Renderer baseSphere; Transform holder;
        Material layered; bool nearGround;   // Meshy ground layers (HDRP LayeredLit) while the camera is low; null = not available
        const float LayersOn = 1800f, LayersOff = 2600f;   // camera altitude hysteresis for the layered material
        Material ChunkMat => nearGround && layered != null ? layered : mat;
        public Body PlanetBody => body; public Material ChunkMaterial => mat; public Renderer BaseSphere => baseSphere;   // for Explore.OrbitDetail
        public static IReadOnlyList<PlanetLod> All => all;
        readonly Node[] roots = new Node[6];
        static readonly Vector3[] faceN = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        static readonly Vector3[] faceA = { Vector3.forward, Vector3.back, Vector3.right, Vector3.right, Vector3.left, Vector3.right };
        static readonly Vector3[] faceB = { Vector3.up, Vector3.up, Vector3.forward, Vector3.back, Vector3.up, Vector3.up };
        int pending;

        sealed class Node
        {
            public int Face, Depth; public Vector2 C; public float S;   // face coords centre, half extent
            public Vector3 Centre; public float Edge;                    // planet-local centre on the ground, edge metres
            public GameObject Go; public Task<ChunkData> Job; public Node[] Kids; public Texture2D TA, TM, TE, TB;
            public bool Ready => Go != null;
        }
        sealed class ChunkData { public Vector3[] V, N; public Vector2[] UV, UV2; public int[] I; public Vector3 Origin; public Color32[] Alb, Mask, Glow, Blend; }
        const int TexRes = 64;

        public static PlanetLod Attach(Body b, Material surfaceMat, Renderer baseSphere)
        {
            if (!PlanetTerrain.Has(b)) return null;
            var go = new GameObject("Terreno LOD"); go.transform.SetParent(b.T, false);
            var chunks = new GameObject("Pedaços"); chunks.transform.SetParent(go.transform, false); chunks.SetActive(false);
            var l = go.AddComponent<PlanetLod>(); l.body = b; l.mat = DetailMaterial(surfaceMat); l.layered = GroundLayers(surfaceMat, b.Planet != null ? b.Planet.Type : PlanetType.Rochoso); l.baseSphere = baseSphere; l.holder = chunks.transform;
            all.Add(l);
            return l;
        }

        void OnDestroy() { all.Remove(this); }

        // ---- close-up ground detail: HDRP Lit detail map on UV1 (metres on the cube face), so the planet albedo
        // gets grain, pebbles and small bumps up close instead of a smooth smear of the planet-wide texture
        public const float DetailTile = 11f;   // metres per repeat of the detail texture
        static Texture2D detailTex;

        static Texture2D Tex(Color32[] px, bool linear)
        {
            var t = new Texture2D(TexRes, TexRes, TextureFormat.RGBA32, true, linear) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            t.SetPixels32(px); t.Apply(true, true);
            return t;
        }

        static Material DetailMaterial(Material surface)
        {
            try
            {
                var m = new Material(surface) { name = surface.name + " (terreno)" };
                m.SetTexture("_DetailMap", DetailTexture());
                m.SetFloat("_UVDetail", 1);   // UV1
                m.SetVector("_UVDetailsMappingMask", new Vector4(0, 1, 0, 0));
                m.SetTextureScale("_DetailMap", Vector2.one);
                m.SetFloat("_DetailAlbedoScale", 1.1f); m.SetFloat("_DetailNormalScale", .9f); m.SetFloat("_DetailSmoothnessScale", 1f);
                m.EnableKeyword("_DETAIL_MAP");
                UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(m);
                return m;
            }
            catch (System.Exception e) { Debug.LogWarning("[Starfall] terreno sem detalhe: " + e.Message); return surface; }
        }

        // ---- close-up ground layers: Meshy grass / rock / sand (Resources StarfallArt/Ground, tileable 2048 albedo) as an
        // HDRP LayeredLit material. Layer 0 = the chunk's painted albedo/mask on UV0 (planet colours, per chunk through the
        // property block), layers 1-3 on UV1 (metres / DetailTile), weighted per chunk by the 64x64 layer mask from Paint.
        // Normal maps (Resources/Starfall/Ground/*_N) were made from each albedo's high-pass.
        static Texture2D[] layerTex, layerNrm; static Texture2D blankLayerMask;
        static readonly string[] layerNames = { "relva", "rocha", "areia" };
        static readonly float[] layerMetres = { 5.5f, 11f, 5.5f }, layerSmooth = { .22f, .18f, .12f }, layerNormal = { .7f, .9f, .6f };

        static Color LayerTint(PlanetType t, int layer)
        {
            if (layer == 0) return t == PlanetType.Verdejante ? new Color(1.2f, 1f, .6f) : t == PlanetType.Oceanico ? new Color(1.05f, 1.05f, .72f) : Color.white;
            if (layer == 1) return t switch
            {
                PlanetType.Rochoso => new Color(.78f, .8f, .88f), PlanetType.Gelado => new Color(.72f, .8f, .92f),
                PlanetType.Vulcanico => new Color(.42f, .37f, .37f), PlanetType.Exotico => new Color(.95f, .8f, 1.05f), _ => Color.white
            };
            return t == PlanetType.Desertico ? new Color(1f, .94f, .86f) : t == PlanetType.Exotico ? new Color(1f, .9f, 1f) : Color.white;
        }

        static Material GroundLayers(Material surface, PlanetType type)
        {
            try
            {
                var sh = Shader.Find("HDRP/LayeredLit");
                if (sh == null) { Debug.LogWarning("[Starfall] camadas do terreno: sem o shader HDRP/LayeredLit"); return null; }
                if (layerTex == null)
                {
                    layerTex = new Texture2D[3]; layerNrm = new Texture2D[3];
                    for (int i = 0; i < 3; i++)
                    {
                        layerTex[i] = Resources.Load<Texture2D>("StarfallArt/Ground/Meshy_" + layerNames[i]);
                        layerNrm[i] = Resources.Load<Texture2D>("Starfall/Ground/Meshy_" + layerNames[i] + "_N");
                        if (layerTex[i] != null) layerTex[i].anisoLevel = 8;   // grazing views of a 5 m tile shimmered into stripes
                    }
                }
                if (layerTex[0] == null || layerTex[1] == null || layerTex[2] == null) { Debug.LogWarning("[Starfall] camadas do terreno: faltam as texturas Meshy"); return null; }
                if (blankLayerMask == null)
                {
                    blankLayerMask = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = "mascara vazia" };
                    var px = new Color32[16]; for (int i = 0; i < 16; i++) px[i] = new Color32(0, 0, 0, 255);
                    blankLayerMask.SetPixels32(px); blankLayerMask.Apply(false, true);
                }
                var m = new Material(sh) { name = surface.name + " (camadas)" };
                m.SetFloat("_LayerCount", 4);
                // layer 0: placeholders from the planet material (so validation turns the map keywords on); chunks override them
                m.SetTexture("_BaseColorMap0", surface.GetTexture("_BaseColorMap")); m.SetTexture("_MaskMap0", surface.GetTexture("_MaskMap"));
                m.SetColor("_BaseColor0", Color.white);
                m.SetFloat("_UVBase0", 0); m.SetVector("_UVMappingMask0", new Vector4(1, 0, 0, 0));
                m.SetFloat("_SmoothnessRemapMin0", 0); m.SetFloat("_SmoothnessRemapMax0", 1); m.SetFloat("_AORemapMin0", 0); m.SetFloat("_AORemapMax0", 1);
                m.SetFloat("_Metallic0", 0);
                for (int i = 0; i < 3; i++)
                {
                    string k = (i + 1).ToString();
                    m.SetTexture("_BaseColorMap" + k, layerTex[i]);
                    m.SetTextureScale("_BaseColorMap" + k, Vector2.one * (DetailTile / layerMetres[i]));
                    m.SetColor("_BaseColor" + k, LayerTint(type, i));
                    if (layerNrm[i] != null) { m.SetTexture("_NormalMap" + k, layerNrm[i]); m.SetFloat("_NormalScale" + k, layerNormal[i]); }
                    m.SetFloat("_UVBase" + k, 1); m.SetVector("_UVMappingMask" + k, new Vector4(0, 1, 0, 0));
                    m.SetFloat("_Smoothness" + k, layerSmooth[i]); m.SetFloat("_Metallic" + k, 0);
                }
                m.SetTexture("_LayerMaskMap", blankLayerMask);
                m.SetFloat("_UVBlendMask", 0); m.SetVector("_UVMappingMaskBlendMask", new Vector4(1, 0, 0, 0));
                m.SetFloat("_UseHeightBasedBlend", 0); m.SetFloat("_UseMainLayerInfluence", 0); m.SetFloat("_ObjectScaleAffectTile", 0);
                var em = surface.GetTexture("_EmissiveColorMap");
                if (em != null) { m.SetTexture("_EmissiveColorMap", em); m.SetColor("_EmissiveColor", surface.GetColor("_EmissiveColor")); m.SetFloat("_UseEmissiveIntensity", 0); }
                m.EnableKeyword("_LAYEREDLIT_4_LAYERS");
                UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(m);
                Debug.Log("[Starfall] camadas do terreno (" + type + "): " + string.Join(" ", m.shaderKeywords));
                return m;
            }
            catch (System.Exception e) { Debug.LogWarning("[Starfall] camadas do terreno falharam: " + e.Message); return null; }
        }

        // tileable fbm: R = albedo (0.5 neutral), G/A = normal y/x, B = smoothness (0.5 neutral). Linear, mipmapped.
        static Texture2D DetailTexture()
        {
            if (detailTex) return detailTex;
            const int S = 512;
            var h = new float[S * S];
            var rng = new System.Random(7177);
            int[] periods = { 4, 8, 16, 32, 64, 128 };
            float[] amps = { .1f, .14f, .3f, .24f, .16f, .1f };   // weak low octaves: no visible checker from afar, fine grain mips to neutral
            for (int o = 0; o < periods.Length; o++)
            {
                int P = periods[o]; var lat = new float[P * P];
                for (int i = 0; i < lat.Length; i++) lat[i] = (float)rng.NextDouble() * 2 - 1;
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float fx = x * (float)P / S, fy = y * (float)P / S; int x0 = (int)fx, y0 = (int)fy;
                        float tx = fx - x0, ty = fy - y0; tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty);
                        int x1 = (x0 + 1) % P, y1 = (y0 + 1) % P;
                        float a = Mathf.Lerp(lat[y0 * P + x0], lat[y0 * P + x1], tx), c = Mathf.Lerp(lat[y1 * P + x0], lat[y1 * P + x1], tx);
                        float v = Mathf.Lerp(a, c, ty);
                        if (o == 3) v = 1 - Mathf.Abs(v) * 2;   // a ridged octave: little cracks and pebbles
                        h[y * S + x] += v * amps[o];
                    }
            }
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float c = h[y * S + x];
                    float dx = h[y * S + (x + 1) % S] - h[y * S + (x + S - 1) % S], dy = h[((y + 1) % S) * S + x] - h[((y + S - 1) % S) * S + x];
                    var n = new Vector3(-dx * 6f, -dy * 6f, 1).normalized;
                    byte B(float f) => (byte)Mathf.Clamp(Mathf.RoundToInt(f * 255), 0, 255);
                    px[y * S + x] = new Color32(B(.5f + c * .32f), B(n.y * .5f + .5f), B(.42f - Mathf.Abs(c) * .15f), B(n.x * .5f + .5f));
                }
            detailTex = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { name = "Detalhe do terreno", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            detailTex.SetPixels32(px); detailTex.Apply(true, true);
            return detailTex;
        }

        Node Make(int face, Vector2 c, float s, int depth)
        {
            var dir = Dir(face, c.x, c.y);
            return new Node { Face = face, C = c, S = s, Depth = depth, Centre = dir * PlanetTerrain.Height(body, dir), Edge = body.Radius * s * 2f * .85f };
        }

        static Vector3 Dir(int f, float u, float v) => (faceN[f] + faceA[f] * u + faceB[f] * v).normalized;

        void Update()
        {
            var cam = Camera.main; if (!cam || body == null) return;
            var camLocal = body.T.InverseTransformPoint(cam.transform.position);
            float alt = camLocal.magnitude - body.Radius;
            bool near = alt < body.Radius * 2.5f && NearestToCamera(cam.transform.position);
            if (!near)
            {
                if (holder.gameObject.activeSelf) { holder.gameObject.SetActive(false); if (baseSphere) baseSphere.enabled = true; }
                return;
            }
            if (!holder.gameObject.activeSelf) holder.gameObject.SetActive(true);
            bool wantLayers = layered != null && alt < (nearGround ? LayersOff : LayersOn);
            if (wantLayers != nearGround)
            {
                nearGround = wantLayers; var cm = ChunkMat;
                foreach (Transform ch in holder) { var cr = ch.GetComponent<MeshRenderer>(); if (cr) cr.sharedMaterial = cm; }
            }
            pending = 0; finished = 0;
            // nearest face first, so the ground under the camera gets the worker jobs before the far side
            for (int f = 0; f < 6; f++) roots[f] ??= Make(f, Vector2.zero, 1f, 0);
            var cdir = camLocal.normalized;
            for (int f = 0; f < 6; f++) faceOrder[f] = f;
            System.Array.Sort(faceOrder, (a, b) => Vector3.Dot(faceN[b], cdir).CompareTo(Vector3.Dot(faceN[a], cdir)));
            foreach (int f in faceOrder) Visit(roots[f], camLocal);
            bool allRoots = true; for (int f = 0; f < 6; f++) allRoots &= roots[f].Ready || Covered(roots[f]);
            if (baseSphere) baseSphere.enabled = !allRoots;
        }

        bool NearestToCamera(Vector3 camPos)
        {
            var U = Universe.Instance; if (!U) return true;
            var n = U.Nearest(camPos, out _);
            return n == body;
        }

        /// <summary>Distance from the centre to the triangle of the chunk actually drawn along a planet-local direction.</summary>
        public static bool RenderedHeight(Body b, Vector3 dir, out float h)
        {
            h = 0;
            PlanetLod l = null; foreach (var x in all) if (x && x.body == b) { l = x; break; }
            if (l == null || !l.holder || !l.holder.gameObject.activeInHierarchy) return false;
            // cube face and face coordinates of the direction (inverse of Dir)
            int f = 0; float best = -2;
            for (int i = 0; i < 6; i++) { float dd = Vector3.Dot(dir, faceN[i]); if (dd > best) { best = dd; f = i; } }
            var root = l.roots[f]; if (root == null || best <= 0) return false;
            var p = dir / best; float u = Vector3.Dot(p, faceA[f]), v = Vector3.Dot(p, faceB[f]);
            // deepest node on the path that is showing
            Node shown = null, n = root;
            while (n != null)
            {
                if (n.Go && n.Go.activeSelf) shown = n;
                if (n.Kids == null) break;
                n = n.Kids[(u >= n.C.x ? 1 : 0) + (v >= n.C.y ? 2 : 0)];
            }
            if (shown == null) return false;
            // the same grid and triangle split as BuildData: quads (a, cc, bb) and (bb, cc, dd), diagonal bb-cc
            float step = 2f * shown.S / Res;
            float gx = Mathf.Clamp((u - (shown.C.x - shown.S)) / step, 0, Res - 1e-4f), gy = Mathf.Clamp((v - (shown.C.y - shown.S)) / step, 0, Res - 1e-4f);
            int ix = (int)gx, iy = (int)gy; float tx = gx - ix, ty = gy - iy;
            float u0 = shown.C.x - shown.S + ix * step, v0 = shown.C.y - shown.S + iy * step;
            Vector3 P(float uu, float vv) { var d = Dir(f, uu, vv); return d * PlanetTerrain.Height(b, d); }
            var pb = P(u0 + step, v0); var pc = P(u0, v0 + step);
            var pa = tx + ty < 1 ? P(u0, v0) : P(u0 + step, v0 + step);
            var nrm = Vector3.Cross(pb - pa, pc - pa);
            float den = Vector3.Dot(nrm, dir); if (Mathf.Abs(den) < 1e-6f) return false;
            h = Vector3.Dot(nrm, pa) / den;
            return h > 0;
        }

        static bool Covered(Node n) { if (n.Kids == null) return false; foreach (var k in n.Kids) if (!k.Ready && !Covered(k)) return false; return true; }

        void Visit(Node n, Vector3 cam)
        {
            float d = Vector3.Distance(cam, n.Centre);
            bool wantSplit = d < SplitK * n.Edge && n.Edge * .5f >= MinChunk;
            if (wantSplit)
            {
                if (n.Kids == null)
                {
                    float h = n.S * .5f;
                    n.Kids = new[]
                    {
                        Make(n.Face, n.C + new Vector2(-h, -h), h, n.Depth + 1), Make(n.Face, n.C + new Vector2(h, -h), h, n.Depth + 1),
                        Make(n.Face, n.C + new Vector2(-h, h), h, n.Depth + 1), Make(n.Face, n.C + new Vector2(h, h), h, n.Depth + 1),
                    };
                }
                bool kidsReady = true;
                // nearest child first (cheap insertion sort of four)
                var ko = new Node[4]; for (int i = 0; i < 4; i++) ko[i] = n.Kids[i];
                for (int i = 1; i < 4; i++) { var x = ko[i]; float dx = (x.Centre - cam).sqrMagnitude; int j = i - 1; while (j >= 0 && (ko[j].Centre - cam).sqrMagnitude > dx) { ko[j + 1] = ko[j]; j--; } ko[j + 1] = x; }
                foreach (var k in ko) { Visit(k, cam); kidsReady &= k.Ready || Covered(k); }
                // keep the parent until every child can draw (no holes while chunks build)
                if (n.Go) n.Go.SetActive(!kidsReady);
                if (!kidsReady) Ensure(n);
                return;
            }
            if (n.Kids != null && d > SplitK * n.Edge * 1.25f) { foreach (var k in n.Kids) Drop(k); n.Kids = null; }
            if (n.Kids != null) foreach (var k in n.Kids) Hide(k);
            Ensure(n);
            if (n.Go) n.Go.SetActive(true);
        }

        static void Hide(Node n) { if (n.Go) n.Go.SetActive(false); if (n.Kids != null) foreach (var k in n.Kids) Hide(k); }

        static void Drop(Node n)
        {
            if (n.Kids != null) foreach (var k in n.Kids) Drop(k);
            if (n.Go) { var mf = n.Go.GetComponent<MeshFilter>(); if (mf && mf.sharedMesh) Destroy(mf.sharedMesh); Destroy(n.Go); }
            if (n.TA) Destroy(n.TA); if (n.TM) Destroy(n.TM); if (n.TE) Destroy(n.TE); if (n.TB) Destroy(n.TB); n.TA = n.TM = n.TE = n.TB = null;
            n.Go = null; n.Job = null; n.Kids = null;
        }

        void Ensure(Node n)
        {
            if (n.Go) return;
            if (n.Job == null)
            {
                if (pending >= BuildsPerFrame || inFlight >= MaxInFlight) return;
                pending++; System.Threading.Interlocked.Increment(ref inFlight);
                var b = body; int face = n.Face; var c = n.C; float s = n.S; float skirt = n.Edge * .03f;
                n.Job = Task.Run(() => { try { return BuildData(b, face, c, s, skirt); } finally { System.Threading.Interlocked.Decrement(ref inFlight); } });
                return;
            }
            if (!n.Job.IsCompleted) return;
            if (n.Job.IsFaulted) { Debug.LogException(n.Job.Exception); n.Job = null; return; }
            if (finished >= FinishPerFrame) return;
            finished++;
            var data = n.Job.Result; n.Job = null;
            var mesh = new Mesh { name = "chunk" };
            mesh.SetVertices(data.V); mesh.SetNormals(data.N); mesh.SetUVs(0, data.UV); mesh.SetUVs(1, data.UV2); mesh.SetTriangles(data.I, 0); mesh.RecalculateBounds(); mesh.RecalculateTangents();
            var go = new GameObject("c"); go.transform.SetParent(holder, false); go.transform.localPosition = data.Origin;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = ChunkMat;
            n.TA = Tex(data.Alb, false); n.TM = Tex(data.Mask, true); n.TE = data.Glow != null ? Tex(data.Glow, false) : null;
            n.TB = layered != null ? Tex(data.Blend, true) : null;
            var mpb = new MaterialPropertyBlock();
            mpb.SetTexture("_BaseColorMap", n.TA); mpb.SetTexture("_MaskMap", n.TM);
            // the same chunk textures under the LayeredLit names (layer 0 = painted ground, plus the layer weights)
            mpb.SetTexture("_BaseColorMap0", n.TA); mpb.SetTexture("_MaskMap0", n.TM);
            if (n.TB) mpb.SetTexture("_LayerMaskMap", n.TB);
            if (n.TE) mpb.SetTexture("_EmissiveColorMap", n.TE);
            r.SetPropertyBlock(mpb);
            r.shadowCastingMode = n.Edge < 3000 ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            n.Go = go;
        }

        static ChunkData BuildData(Body b, int face, Vector2 c, float s, float skirt)
        {
            int n = Res + 1, inner = n * n, ring = 4 * Res;
            var V = new Vector3[inner + ring]; var N = new Vector3[inner + ring]; var UV = new Vector2[inner + ring]; var UV2 = new Vector2[inner + ring];
            float metre = b.Radius / DetailTile;
            var origin = Dir(face, c.x, c.y) * b.Radius;
            float step = 2f * s / Res;
            var dirs = new Vector3[inner]; var hs = new float[inner];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int k = j * n + i; float u = c.x - s + i * step, v = c.y - s + j * step;
                    var d = Dir(face, u, v); float h = PlanetTerrain.Height(b, d);
                    dirs[k] = d; hs[k] = h; V[k] = d * h - origin;
                    UV2[k] = new Vector2(u * metre, v * metre);
                }
            // edge stitching: odd border vertices take the mean of their two even neighbours, so this border matches a
            // neighbour one level coarser (whose edge has only the even vertices) and a same-size neighbour does the same.
            // Without it a dry fine chunk next to a wet coarse one showed its skirt as a straight sand wall in the sea.
            for (int t = 1; t < Res; t += 2)
            {
                void Stitch(int k, int a, int bb) { hs[k] = (hs[a] + hs[bb]) * .5f; V[k] = dirs[k] * hs[k] - origin; }
                Stitch(t, t - 1, t + 1);                                   // bottom row
                Stitch(Res * n + t, Res * n + t - 1, Res * n + t + 1);     // top row
                Stitch(t * n, (t - 1) * n, (t + 1) * n);                   // left column
                Stitch(t * n + Res, (t - 1) * n + Res, (t + 1) * n + Res); // right column
            }
            // normals from neighbouring samples (one step out at the borders, so chunks shade seamlessly)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int k = j * n + i; float u = c.x - s + i * step, v = c.y - s + j * step;
                    Vector3 P(float uu, float vv) { var d = Dir(face, uu, vv); return d * PlanetTerrain.Height(b, d); }
                    var px = i < Res ? V[k + 1] + origin : P(u + step, v); var mx = i > 0 ? V[k - 1] + origin : P(u - step, v);
                    var py = j < Res ? V[k + n] + origin : P(u, v + step); var my = j > 0 ? V[k - n] + origin : P(u, v - step);
                    var nn = Vector3.Cross(py - my, px - mx).normalized;
                    if (Vector3.Dot(nn, dirs[k]) < 0) nn = -nn;
                    N[k] = nn;
                }
            // chunk-local UVs onto the chunk's own painted textures (texel centres on the chunk edges, so neighbours meet)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                    UV[j * n + i] = new Vector2((.5f + i / (float)Res * (TexRes - 1)) / TexRes, (.5f + j / (float)Res * (TexRes - 1)) / TexRes);
            var alb = new Color32[TexRes * TexRes]; var msk = new Color32[TexRes * TexRes]; var bln = new Color32[TexRes * TexRes]; var glw = PlanetTerrain.Volcanic(b) ? new Color32[TexRes * TexRes] : null;
            for (int y = 0; y < TexRes; y++)
                for (int x = 0; x < TexRes; x++)
                {
                    float fx = x / (float)(TexRes - 1), fy = y / (float)(TexRes - 1);
                    var d = Dir(face, c.x - s + fx * 2 * s, c.y - s + fy * 2 * s);
                    // slope from the vertex normals (bilinear)
                    float gx = fx * Res, gy = fy * Res; int i0 = Mathf.Min(Res - 1, (int)gx), j0 = Mathf.Min(Res - 1, (int)gy); float tx = gx - i0, ty = gy - j0;
                    var nn = Vector3.Lerp(Vector3.Lerp(N[j0 * n + i0], N[j0 * n + i0 + 1], tx), Vector3.Lerp(N[(j0 + 1) * n + i0], N[(j0 + 1) * n + i0 + 1], tx), ty);
                    float slope = 1 - Vector3.Dot(nn.normalized, d);
                    PlanetTerrain.Paint(b, d, slope, out alb[y * TexRes + x], out msk[y * TexRes + x], out var ge, out bln[y * TexRes + x]);
                    if (glw != null) glw[y * TexRes + x] = ge;
                }
            var I = new List<int>(Res * Res * 6 + ring * 12);
            // Unity's front face for (a, b, c) has normal Cross(b - a, c - a): pick the winding that faces outward
            // decide from the actual geometry of the first quad (robust to any face-axis handedness)
            var t0 = Vector3.Cross(V[n] - V[0], V[1] - V[0]);
            bool flip = Vector3.Dot(t0, dirs[0]) < 0;
            for (int j = 0; j < Res; j++)
                for (int i = 0; i < Res; i++)
                {
                    int a = j * n + i, bb = a + 1, cc = a + n, dd = cc + 1;
                    if (!flip) { I.Add(a); I.Add(cc); I.Add(bb); I.Add(bb); I.Add(cc); I.Add(dd); }
                    else { I.Add(a); I.Add(bb); I.Add(cc); I.Add(bb); I.Add(dd); I.Add(cc); }
                }
            // skirts: a strip hanging down from every border vertex hides cracks between chunks of different size
            var border = new List<int>(ring);
            for (int i = 0; i < Res; i++) border.Add(i);                    // bottom, left to right
            for (int j = 0; j < Res; j++) border.Add(j * n + Res);          // right, bottom to top
            for (int i = Res; i > 0; i--) border.Add(Res * n + i);          // top, right to left
            for (int j = Res; j > 0; j--) border.Add(j * n);                // left, top to bottom
            for (int e = 0; e < ring; e++)
            {
                int src = border[e], k = inner + e;
                V[k] = V[src] - dirs[src] * skirt; N[k] = N[src]; UV[k] = UV[src]; UV2[k] = UV2[src];
            }
            for (int e = 0; e < ring; e++)
            {
                int a = border[e], bb = border[(e + 1) % ring], a2 = inner + e, b2 = inner + (e + 1) % ring;
                I.Add(a); I.Add(bb); I.Add(a2); I.Add(bb); I.Add(b2); I.Add(a2);
                I.Add(a); I.Add(a2); I.Add(bb); I.Add(bb); I.Add(a2); I.Add(b2);   // both windings: skirts never vanish
            }
            return new ChunkData { V = V, N = N, UV = UV, UV2 = UV2, Alb = alb, Mask = msk, Glow = glw, Blend = bln, I = I.ToArray(), Origin = origin };
        }
    }
}
