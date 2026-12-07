// Real water on planet seas: a curved patch of the Starfall/Ocean shader that follows the camera over the nearest
// planet with oceans, at sea level, fading out at its rim into the painted sea of the terrain (seen from orbit).
// Waves live in planet space inside the shader, so moving the patch does not make them swim.
// Clients only; boots itself after the scene loads.
using Starfall.Gen;
using Starfall.World;
using UnityEngine;

namespace Starfall.Explore
{
    public sealed class Ocean : MonoBehaviour
    {
        const float PatchRadius = 9000f, MaxAltitude = 20000f, Lift = .25f;
        Material mat; MeshRenderer mr; Light sun; float sunSearchAt; Body meshFor;
        MeshFilter mf; Vector3 refL = new(float.NaN, 0, 0); readonly float[] ph0 = new float[8];
        // must match WD/WL in Ocean.shader
        static readonly Vector3[] WD = { new(.80f, .10f, .59f), new(-.30f, .62f, .72f), new(.55f, -.70f, .45f), new(-.85f, -.20f, .48f), new(.12f, .95f, -.28f), new(.66f, .44f, -.61f), new(-.52f, .31f, -.80f), new(.27f, -.42f, -.87f) };
        static readonly float[] WL = { 61, 37, 23, 14.5f, 9.1f, 5.7f, 3.3f, 2.1f };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var sh = Shader.Find("Starfall/Ocean");
            if (sh == null || !sh.isSupported) { Debug.LogWarning("[Starfall] Ocean shader missing: seas stay painted"); return; }
            var go = new GameObject("Oceano"); DontDestroyOnLoad(go);
            var o = go.AddComponent<Ocean>();
            o.mat = new Material(sh) { renderQueue = 2995 };   // before the atmosphere shell (3000), so distant water gets hazed
            o.mf = go.AddComponent<MeshFilter>();
            o.mr = go.AddComponent<MeshRenderer>(); o.mr.sharedMaterial = o.mat;
            o.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; o.mr.receiveShadows = false;
            o.mr.enabled = false;
        }

        static bool HasWater(PlanetType t) => t is PlanetType.Oceanico or PlanetType.Verdejante or PlanetType.Exotico or PlanetType.Desertico;

        /// <summary>Polar grid curved to the sphere: dense rings near the centre, wide ones toward the rim.</summary>
        static Mesh Patch(float R)
        {
            const int rings = 90, segs = 128;
            var b = new MeshBuilder();
            b.V.Add(new Vector3(0, 0, 0)); b.UV.Add(Vector2.zero);
            for (int i = 1; i <= rings; i++)
            {
                float r = PatchRadius * Mathf.Pow(i / (float)rings, 2.3f);
                float drop = R - Mathf.Sqrt(Mathf.Max(0, R * R - r * r));
                for (int j = 0; j < segs; j++)
                {
                    float a = j / (float)segs * Mathf.PI * 2;
                    b.V.Add(new Vector3(Mathf.Cos(a) * r, -drop, Mathf.Sin(a) * r)); b.UV.Add(Vector2.zero);
                }
            }
            for (int j = 0; j < segs; j++) { b.I.Add(0); b.I.Add(1 + (j + 1) % segs); b.I.Add(1 + j); }
            for (int i = 1; i < rings; i++)
                for (int j = 0; j < segs; j++)
                {
                    int a0 = 1 + (i - 1) * segs + j, a1 = 1 + (i - 1) * segs + (j + 1) % segs, c0 = a0 + segs, c1 = a1 + segs;
                    b.I.Add(a0); b.I.Add(a1); b.I.Add(c0); b.I.Add(a1); b.I.Add(c1); b.I.Add(c0);
                }
            var m = b.ToMesh("oceano", true);
            m.bounds = new Bounds(Vector3.zero, new Vector3(PatchRadius * 2, 400, PatchRadius * 2));
            return m;
        }

        void LateUpdate()
        {
            var U = Universe.Instance; var cam = Camera.main;
            if (U == null || !U.Ready || cam == null || U.Sys == null) { mr.enabled = false; return; }
            var cp = cam.transform.position;
            var b = U.Nearest(cp, out float alt);
            if (b == null || b.IsStar || b.Planet == null || !HasWater(b.Planet.Type) || !PlanetTerrain.Has(b) || alt > MaxAltitude) { mr.enabled = false; return; }
            if (meshFor != b) { mf.sharedMesh = Patch(b.Radius); meshFor = b; }
            var up = (cp - b.Center).normalized;
            transform.SetPositionAndRotation(b.Center + up * (b.Radius + Lift), Quaternion.FromToRotation(Vector3.up, up));
            mr.enabled = true;

            if (sun == null && Time.time > sunSearchAt)
            {
                sunSearchAt = Time.time + 2f; float best = -1;
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional && l.intensity > best) { best = l.intensity; sun = l; }
            }
            var sunDir = U.Star != null ? (U.Star.Center - cp).normalized : Vector3.up;
            var sunCol = sun ? sun.color * sun.intensity : new Color(4f, 3.8f, 3.5f);
            var T = SystemGenerator.Types[b.Planet.Type];
            var air = T.HasAtmo ? T.Atmo : new Color(.5f, .6f, .7f);
            var (deep, crest) = b.Planet.Type switch
            {
                PlanetType.Exotico => (new Color(.08f, .04f, .14f), new Color(.35f, .15f, .45f)),
                PlanetType.Desertico => (new Color(.02f, .12f, .14f), new Color(.1f, .45f, .4f)),
                _ => (new Color(.03f, .15f, .23f), new Color(.08f, .48f, .48f)),
            };
            mat.SetColor("_Deep", deep); mat.SetColor("_Shallow", crest);
            mat.SetColor("_Sky", air * 1.2f);
            mat.SetVector("_SunDir", sunDir); mat.SetColor("_SunCol", sunCol);
            mat.SetFloat("_Fade", PatchRadius); mat.SetFloat("_Rough", .5f);
            // waves are computed around a reference point snapped near the camera; their phase there comes from doubles
            var camL = b.T.InverseTransformPoint(cp);
            var snapped = new Vector3(Mathf.Round(camL.x / 2000f) * 2000f, Mathf.Round(camL.y / 2000f) * 2000f, Mathf.Round(camL.z / 2000f) * 2000f);
            if (snapped != refL)
            {
                refL = snapped;
                for (int k = 0; k < 8; k++)
                {
                    double kk = 2 * System.Math.PI / WL[k];
                    double ph = ((double)refL.x * WD[k].x + (double)refL.y * WD[k].y + (double)refL.z * WD[k].z) * kk;
                    ph0[k] = (float)(ph % (2 * System.Math.PI));
                }
            }
            mat.SetFloatArray("_Ph0", ph0); mat.SetVector("_Ref", refL);
            mat.SetMatrix("_PlanetW2L", Matrix4x4.Translate(-refL) * b.T.worldToLocalMatrix); mat.SetMatrix("_PlanetL2W", b.T.localToWorldMatrix);
        }
    }
}
