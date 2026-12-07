// Cannon visuals only: a muzzle flash, a glowing ball that flies with the shot's velocity, and a burst where it lands.
using System.Collections.Generic;
using Starfall.Gen;
using UnityEngine;

namespace Starfall.Ship
{
    public static class CannonFx
    {
        static Mesh sphere;
        static Material ballMat;
        static readonly List<FxBall> live = new();

        static Mesh Sphere => sphere ? sphere : sphere = MeshGen.Sphere(1, 14, 10);

        public static void Shot(Vector3 muzzle, Vector3 vel)
        {
            Burst(muzzle, new Color(1f, .7f, .3f) * 9f, .4f, 3.5f, .22f);
            Burst(muzzle + vel.normalized * 2f, new Color(.6f, .45f, .4f) * 1.2f, 1f, 5f, .9f);
            if (!ballMat) ballMat = Mats.Glow(new Color(1f, .55f, .2f) * 12f);
            var go = Make("Bala", ballMat, muzzle, .35f);
            var b = go.AddComponent<FxBall>(); b.Vel = vel; live.Add(b);
        }

        public static void Impact(Vector3 at, bool hitShip)
        {
            Burst(at, new Color(1f, .5f, .15f) * 10f, 1f, hitShip ? 9f : 6f, .55f);
            Burst(at, new Color(1f, .9f, .6f) * 16f, .5f, hitShip ? 4f : 3f, .2f);
            if (hitShip) for (int i = 0; i < 6; i++) Spark(at, Random.onUnitSphere * Random.Range(8f, 22f));
            // the visual ball that made this hole stops here
            for (int i = live.Count - 1; i >= 0; i--)
            {
                if (live[i] == null) { live.RemoveAt(i); continue; }
                if ((live[i].transform.position - at).sqrMagnitude < 60f * 60f) { Object.Destroy(live[i].gameObject); live.RemoveAt(i); break; }
            }
        }

        static void Spark(Vector3 at, Vector3 vel)
        {
            var go = Make("Faísca", Mats.Glow(new Color(1f, .7f, .3f) * 8f), at, .12f);
            var b = go.AddComponent<FxBall>(); b.Vel = vel; b.Life = .8f; b.OwnsMaterial = true;
        }

        static void Burst(Vector3 at, Color hdr, float r0, float r1, float life)
        {
            var mat = Mats.Glow(hdr);
            var go = Make("Clarão", mat, at, r0);
            var f = go.AddComponent<FxBurst>(); f.Mat = mat; f.Color = hdr; f.R0 = r0; f.R1 = r1; f.Life = life;
        }

        static GameObject Make(string name, Material mat, Vector3 at, float r)
        {
            var go = new GameObject(name);
            go.transform.position = at; go.transform.localScale = Vector3.one * r;
            go.AddComponent<MeshFilter>().sharedMesh = Sphere;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }
    }

    public sealed class FxBall : MonoBehaviour
    {
        public Vector3 Vel; public float Life = 5f; public bool OwnsMaterial;
        void Update()
        {
            transform.position += Vel * Time.deltaTime;
            Life -= Time.deltaTime;
            if (Life <= 0) Destroy(gameObject);
        }
        void OnDestroy() { if (OwnsMaterial && TryGetComponent(out MeshRenderer r)) Destroy(r.sharedMaterial); }
    }

    public sealed class FxBurst : MonoBehaviour
    {
        public Material Mat; public Color Color; public float R0, R1, Life; float t;
        void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / Life);
            transform.localScale = Vector3.one * Mathf.Lerp(R0, R1, 1 - (1 - k) * (1 - k));
            Mat.SetColor("_UnlitColor", Color * (1 - k) * (1 - k));
            if (t >= Life) Destroy(gameObject);
        }
        void OnDestroy() { if (Mat) Destroy(Mat); }
    }
}
