// Turns the black space sky into a planet's day sky while the camera is inside that planet's atmosphere: a
// camera-centred dome (Starfall/SkyDome) tinted with the planet's air colour, faded by altitude and daylight.
using Starfall.Gen;
using UnityEngine;

namespace Starfall.World
{
    public sealed class AtmosphereSky : MonoBehaviour
    {
        const float DomeRadius = 9000f;
        Material mat; MeshRenderer mr;

        public static AtmosphereSky Create(Transform parent)
        {
            // the scattering shell (Starfall/Atmosphere) now draws the day sky, haze and sunsets itself
            var shell = Shader.Find("Starfall/Atmosphere"); if (shell != null && shell.isSupported) return null;
            var sh = Shader.Find("Starfall/SkyDome");
            if (sh == null || !sh.isSupported) return null;
            var go = new GameObject("Céu da atmosfera"); go.transform.SetParent(parent, false);
            var s = go.AddComponent<AtmosphereSky>();
            s.mat = new Material(sh) { renderQueue = 2990 };   // before other transparents (clouds, atmosphere shells)
            go.AddComponent<MeshFilter>().sharedMesh = MeshGen.Sphere(DomeRadius, 48, 32);
            s.mr = go.AddComponent<MeshRenderer>(); s.mr.sharedMaterial = s.mat;
            s.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; s.mr.receiveShadows = false;
            s.mr.enabled = false;
            return s;
        }

        void LateUpdate()
        {
            var U = Universe.Instance; var cam = Camera.main;
            if (!U || !U.Ready || !cam || U.Sys == null) { mr.enabled = false; return; }
            var cp = cam.transform.position;
            var b = U.Nearest(cp, out float alt);
            if (b == null || b.IsStar || b.Planet == null) { mr.enabled = false; return; }
            var T = SystemGenerator.Types[b.Planet.Type];
            float top = b.Radius * .07f;
            if (!T.HasAtmo || alt > top) { mr.enabled = false; return; }
            var up = (cp - b.Center).normalized;
            var sunDir = U.Star != null ? (U.Star.Center - cp).normalized : Vector3.up;
            float day = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.12f, .25f, Vector3.Dot(up, sunDir)));
            float density = 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01(alt / top));
            mr.enabled = day * density > .01f;
            transform.position = cp;
            mat.SetColor("_Color", T.Atmo); mat.SetVector("_Up", up); mat.SetVector("_SunDir", sunDir);
            mat.SetFloat("_Day", day); mat.SetFloat("_Density", density); mat.SetFloat("_Bright", 1.55f);
        }
    }
}
