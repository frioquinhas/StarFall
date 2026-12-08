// Sea of clouds (concept frame h1): on exotic, lush and icy worlds a low cloud layer fills the valleys and the
// mountain tops, mesas and spires stand out of it. The layer sits between two radii picked from the planet's own
// land heights (its top at about the 55th percentile, so higher ground pokes through). Drawn by Starfall/CloudSea
// from a small back-faced sphere that follows the camera; clients only, boots itself.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using Starfall.World;
using UnityEngine;

namespace Starfall.Explore
{
    public sealed class CloudSea : MonoBehaviour
    {
        const float MaxAltitude = 60000f;
        Material mat; MeshRenderer mr; Light sun; float sunSearchAt;
        static readonly Dictionary<Body, Vector2> layers = new();   // base, top altitude above the radius (x = NaN: none)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var sh = Shader.Find("Starfall/CloudSea");
            if (sh == null || !sh.isSupported) { Debug.LogWarning("[Starfall] CloudSea shader missing"); return; }
            var go = new GameObject("Mar de nuvens"); DontDestroyOnLoad(go);
            var c = go.AddComponent<CloudSea>();
            c.mat = new Material(sh) { renderQueue = 2997 };   // after the ocean (2995), before the atmosphere (3000)
            var prim = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var mesh = prim.GetComponent<MeshFilter>().sharedMesh; Destroy(prim);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            c.mr = go.AddComponent<MeshRenderer>(); c.mr.sharedMaterial = c.mat;
            c.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; c.mr.receiveShadows = false;
            c.mr.enabled = false;
        }

        static bool Wants(PlanetType t) => t is PlanetType.Exotico or PlanetType.Verdejante or PlanetType.Gelado;   // worlds with air (barren rock has none)

        /// <summary>Cloud layer of a world (base and top altitude in metres above its radius), or false if it has none.</summary>
        public static bool Layer(Body b, out float baseAlt, out float topAlt)
        {
            baseAlt = topAlt = 0;
            if (b == null || b.Planet == null || !Wants(b.Planet.Type) || !PlanetTerrain.Has(b) || !SystemGenerator.Types[b.Planet.Type].HasAtmo) return false;
            if (!layers.TryGetValue(b, out var l))
            {
                var hs = new List<float>(1500); var rng = new Rng(Rng.Hash("mar-de-nuvens/" + b.Planet.Index));
                for (int i = 0; i < 1500; i++)
                {
                    var d = new Vector3(rng.Range(-1f, 1f), rng.Range(-1f, 1f), rng.Range(-1f, 1f));
                    if (d.sqrMagnitude < .01f || d.sqrMagnitude > 1) continue;
                    float h = PlanetTerrain.Height(b, d.normalized) - b.Radius;
                    if (h > 1) hs.Add(h);
                }
                if (hs.Count < 50) l = new Vector2(float.NaN, 0);
                else
                {
                    hs.Sort();
                    float p55 = hs[(int)(hs.Count * .55f)], p90 = hs[(int)(hs.Count * .9f)];
                    float thick = Mathf.Clamp((p90 - p55) * .6f, 220f, 900f);
                    l = new Vector2(Mathf.Max(2f, p55 - thick), p55);
                    Debug.Log($"[Starfall] Mar de nuvens em {b.Name}: {l.x:0}-{l.y:0} m");
                }
                layers[b] = l;
            }
            if (float.IsNaN(l.x)) return false;
            baseAlt = l.x; topAlt = l.y; return true;
        }

        void LateUpdate()
        {
            var U = Universe.Instance; var cam = Camera.main;
            if (U == null || !U.Ready || cam == null || U.Sys == null) { mr.enabled = false; return; }
            var cp = cam.transform.position;
            var b = U.Nearest(cp, out float alt);
            if (b == null || b.IsStar || alt > MaxAltitude || !Layer(b, out float lo, out float hi)) { mr.enabled = false; return; }
            // a big sphere around the main camera, so it also encloses the other cameras nearby (AutoTest shots, cutscenes)
            transform.SetPositionAndRotation(cp, Quaternion.identity); transform.localScale = Vector3.one * 60000f;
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
            mat.SetVector("_SunDir", sunDir); mat.SetColor("_SunCol", sunCol * .3f);   // ~ a white diffuse surface under the same sun
            mat.SetColor("_Sky", Color.Lerp(air, Color.white, .35f) * .55f);
            mat.SetVector("_Centre", b.Center - cp);
            mat.SetVector("_Radii", new Vector4(b.Radius + lo, b.Radius + hi, 15000f, 45000f));
            mat.SetFloat("_Fade", 1f);
            mat.SetMatrix("_Rot", Matrix4x4.Rotate(Quaternion.Inverse(b.T.rotation)));
            float tt = Time.time; mat.SetVector("_Drift", new Vector4(tt * 2.2f, 0, tt * 1.3f, 0));
        }
    }
}
