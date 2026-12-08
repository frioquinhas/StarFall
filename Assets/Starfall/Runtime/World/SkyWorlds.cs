// Real worlds in the home planet's sky (Pedro: planets, clouds and mountains seen in the sky are real objects,
// never painted). A huge ringed gas giant hangs over the dusk side and an ocean moon-world over the night side.
// They are true 3D spheres and rings lit by the real star, with surface maps baked once on the GPU at 4096x2048
// (Hidden/Starfall/PlanetBake). Visual only: no gravity, no landing. Boots itself on clients.
using Starfall.Gen;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Starfall.World
{
    public sealed class SkyWorlds : MonoBehaviour
    {
        public static SkyWorlds Instance { get; private set; }
        public Transform Giant { get; private set; }
        public Transform Moon { get; private set; }
        bool built;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var go = new GameObject("Mundos do céu"); DontDestroyOnLoad(go);
            Instance = go.AddComponent<SkyWorlds>();
        }

        void Update()
        {
            var U = Universe.Instance;
            if (built || U == null || !U.Ready) return;
            built = true;
            var home = U.Bodies.Find(b => b.Planet != null && b.Planet.Index == U.Sys.HomePlanet);
            if (home == null || U.Star == null) return;
            var sh = Shader.Find("Hidden/Starfall/PlanetBake");
            if (sh == null || !sh.isSupported) { Debug.LogWarning("[Starfall] PlanetBake shader missing"); return; }
            var bake = new Material(sh);
            float R = home.Radius;
            var toSun = (U.Star.Center - home.Center).normalized;
            var side = Vector3.Cross(toSun, Vector3.up).normalized; if (side.sqrMagnitude < .1f) side = Vector3.right;
            var north = Vector3.Cross(side, toSun).normalized;

            // the giant: seen from the dusk band (the sky-surf stage stands at toSun*.14+side*.99) it rises ~25 degrees
            // above the horizon, 50 degrees left of the sun, and spans ~28 degrees of sky
            var dusk = (toSun * .14f + side * .99f).normalized;
            var t = Quaternion.AngleAxis(-50f, dusk) * Vector3.ProjectOnPlane(toSun, dusk).normalized;
            var dG = (dusk * Mathf.Cos(62f * Mathf.Deg2Rad) + t * Mathf.Sin(62f * Mathf.Deg2Rad)).normalized;
            Giant = MakeWorld("Gigante do céu", home, dG * 14f * R, 3.3f * R, Bake(bake, 0, 3.7f), new Color(.85f, .7f, .6f));
            AddRings(Giant, 3.3f * R * 1.35f, 3.3f * R * 2.25f, Quaternion.FromToRotation(Vector3.up, (north * .9f + side * .3f).normalized) * Quaternion.Euler(0, 0, 12f));

            // the moon-world: over the night side, away from the sun, so from the night shores it shows a full face
            var dM = (-toSun * .6f + north * .8f).normalized;
            Moon = MakeWorld("Lua-mundo", home, dM * 7.5f * R, .75f * R, Bake(bake, 1, 11.3f), new Color(.6f, .8f, 1f));
            Debug.Log($"[Starfall] Sky worlds: giant {Giant.position - home.Center} moon {Moon.position - home.Center}");
        }

        static RenderTexture Bake(Material bake, int kind, float seed)
        {
            var rt = new RenderTexture(4096, 2048, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            { useMipMap = true, autoGenerateMips = true, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            rt.Create();
            bake.SetFloat("_Kind", kind); bake.SetFloat("_Seed", seed);
            Graphics.Blit(null, rt, bake);
            return rt;
        }

        static Transform MakeWorld(string name, Body home, Vector3 offset, float radius, Texture map, Color tint)
        {
            var g = new GameObject(name).transform;
            g.SetParent(home.T, true);   // turns with the home planet, so it keeps its place in that sky
            g.position = home.Center + offset;
            g.rotation = Quaternion.Euler(8f, 30f, 0);
            var mf = g.gameObject.AddComponent<MeshFilter>(); mf.sharedMesh = MeshGen.Sphere(radius, 192, 128);
            var mr = g.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Mats.Lit(Color.white, .25f, 0f, map);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g;
        }

        // dusty ice rings: broad bands with soft gaps and fine ringlets, pale gold to rose
        static void AddRings(Transform planet, float inner, float outer, Quaternion tilt)
        {
            const int RW = 2048;
            var strip = new Color32[RW * 4];
            var rng = new System.Random(77);
            float f1 = 7, f2 = 31, f3 = 120, f4 = 410;
            for (int x = 0; x < RW; x++)
            {
                float u = x / (RW - 1f);
                float broad = .55f + .3f * Mathf.Sin(u * f1 + 1.3f) + .15f * Mathf.Sin(u * f2 + 4.1f);
                float fine = .78f + .14f * Mathf.Sin(u * f3) + .08f * Mathf.Sin(u * f4 + 2f);
                float edge = Mathf.SmoothStep(0, 1, u / .06f) * Mathf.SmoothStep(0, 1, (1 - u) / .12f);
                float gap = (1 - .92f * Mathf.Exp(-Mathf.Pow((u - .62f) / .025f, 2))) * (1 - .6f * Mathf.Exp(-Mathf.Pow((u - .3f) / .01f, 2)));
                float a = Mathf.Clamp01(broad * fine * edge * gap) * .9f;
                var c = Color.Lerp(Color.Lerp(new Color(.97f, .88f, .72f), new Color(.88f, .7f, .66f), Mathf.Sin(u * f2 * .5f) * .5f + .5f), new Color(.8f, .82f, .88f), u * .5f);
                var c32 = new Color32((byte)(c.r * 255), (byte)(c.g * 255), (byte)(c.b * 255), (byte)(a * 255));
                for (int y = 0; y < 4; y++) strip[y * RW + x] = c32;
            }
            var tex = new Texture2D(RW, 4, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
            tex.SetPixels32(strip); tex.Apply(true);
            var ring = new GameObject("Anéis").transform; ring.SetParent(planet, false);
            ring.rotation = tilt;
            var m = Mats.LitTransparent(Color.white, tex, .1f);
            m.SetFloat("_DoubleSidedEnable", 1); HDMaterial.ValidateMaterial(m);
            ring.gameObject.AddComponent<MeshFilter>().sharedMesh = MeshGen.Ring(inner, outer, 512);
            var mr = ring.gameObject.AddComponent<MeshRenderer>(); mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
