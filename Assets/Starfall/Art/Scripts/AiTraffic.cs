// Ambient sky traffic around the pirate port: AI-generated ships (see AiArt) fly slow, banked loops above the
// port so the harbour feels busy. Visual only: no collisions, no networking, deterministic from the port seed.
using System.Collections.Generic;
using Starfall.World;
using UnityEngine;

namespace Starfall.Art
{
    public sealed class AiTraffic : MonoBehaviour
    {
        // model id, length class (m) used for spacing and speed
        static readonly (string id, float len)[] Fleet =
        {
            ("AI_NaveHangar", 40), ("AI_NaveCaca", 18), ("AI_Inimigo", 22), ("AI_BaleiaCeu", 70),
        };

        sealed class Flyer { public GameObject Go; public float Radius, Height, Speed, Phase, Wobble, Dir; }
        readonly List<Flyer> flyers = new();
        sealed class Piece { public GameObject Go; public Vector3 Off; public float Spin, Bob; }
        readonly List<Piece> pieces = new();
        Universe built;
        Transform root;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<AiTraffic>()) return;
            var go = new GameObject("Starfall.AiTraffic"); DontDestroyOnLoad(go); go.AddComponent<AiTraffic>();
        }

        void Update()
        {
            var U = Universe.Instance;
            bool ok = U != null && U.Ready && U.Port != null;
            if (!ok || built != U) { if (root) Destroy(root.gameObject); flyers.Clear(); pieces.Clear(); built = null; }
            if (!ok) return;
            if (built == null) Spawn(U);

            var c = U.Port.Center;
            var up = Vector3.up;   // the port is built along world up (PortLayout), so its traffic flies level with it
            var east = Vector3.Cross(up, Mathf.Abs(up.y) > .9f ? Vector3.right : Vector3.up).normalized;
            var north = Vector3.Cross(east, up);
            float t = Time.time;
            foreach (var f in flyers)
            {
                if (!f.Go) continue;
                float a = f.Phase + f.Dir * t * f.Speed / f.Radius;
                float h = f.Height + Mathf.Sin(t * .11f + f.Phase * 3) * f.Wobble;
                var pos = c + up * h + (east * Mathf.Cos(a) + north * Mathf.Sin(a)) * f.Radius;
                var vel = (-east * Mathf.Sin(a) + north * Mathf.Cos(a)) * f.Dir;
                var bank = Quaternion.AngleAxis(-f.Dir * 14f, vel);
                f.Go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(vel, bank * up));
            }
            foreach (var p in pieces)
            {
                if (!p.Go) continue;
                var pos = c + east * p.Off.x + up * (p.Off.y + Mathf.Sin(t * .2f + p.Off.x) * p.Bob) + north * p.Off.z;
                p.Go.transform.SetPositionAndRotation(pos, Quaternion.AngleAxis(t * p.Spin, up) * Quaternion.LookRotation(north, up));
            }
        }

        void Spawn(Universe U)
        {
            built = U;
            root = new GameObject("AI traffic").transform;   // positions are set from the live port centre every frame
            var rng = new System.Random(U.Port.Name != null ? U.Port.Name.GetHashCode() : 1234);
            // set pieces: a floating rock village and a trading station above the harbour
            void Add(string id, Vector3 off, float spin, float bob)
            {
                var go = AiArt.Prop(id, root, false);
                if (go != null) pieces.Add(new Piece { Go = go, Off = off, Spin = spin, Bob = bob });
            }
            Add("AI_IlhaFlutuante", new Vector3(1500, 200, -900), 0, 6);
            Add("AI_Estacao", new Vector3(-2200, 700, 2000), .6f, 0);
            int n = 0;
            for (int k = 0; k < 8; k++)
            {
                var (id, len) = Fleet[k % Fleet.Length];
                var go = AiArt.Prop(id, root, false, true);
                if (go == null) continue;
                go.name = id + " (tráfego)";
                if (id != "AI_BaleiaCeu") AiArt.AddEngineGlow(go, new Color(.35f, .7f, 1f) * 2.2f);
                flyers.Add(new Flyer
                {
                    Go = go,
                    Radius = 320 + n * 110 + (float)rng.NextDouble() * 80,
                    Height = 140 + (float)rng.NextDouble() * 320,
                    Speed = 10 + 60 / Mathf.Sqrt(len) * 4 + (float)rng.NextDouble() * 8,
                    Phase = (float)rng.NextDouble() * Mathf.PI * 2,
                    Wobble = 10 + (float)rng.NextDouble() * 25,
                    Dir = rng.NextDouble() < .5 ? 1 : -1,
                });
                n++;
            }
        }
    }
}
