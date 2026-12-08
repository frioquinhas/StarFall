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
            ("AI_NaveHangar", 40), ("AI_NaveCaca", 18), ("AI_Inimigo", 22), ("AI_BaleiaCeu", 70), ("AI_GaleaoVermelho", 45), ("AI_Barcaca", 30), ("AI_Skiff", 7), ("AI_NaveCaca2", 18),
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
                // people and props standing on the harbour rock face the spire; everything else keeps a fixed heading
                var face = p.Off.y == 0 ? -(east * p.Off.x + north * p.Off.z).normalized : north;
                p.Go.transform.SetPositionAndRotation(pos, Quaternion.AngleAxis(t * p.Spin, up) * Quaternion.LookRotation(face, up));
            }
        }

        // TRELLIS ships and the Meshy craft whose blue thrusters the references show lit; other Meshy models bake their own look
        static readonly HashSet<string> MeshyGlow = new() { "MESHY_Barcaca", "MESHY_Skiff", "MESHY_PranchaJato", "MESHY_NaveCaca", "MESHY_NaveCaca2", "MESHY_GaleaoVermelho", "MESHY_NaveCapital", "MESHY_Inimigo", "MESHY_NaveHangar" };
        static bool Glows(string id) => !id.StartsWith("MESHY_") || MeshyGlow.Contains(id);

        void Spawn(Universe U)
        {
            built = U;
            root = new GameObject("AI traffic").transform;   // positions are set from the live port centre every frame
            var rng = new System.Random(U.Port.Name != null ? U.Port.Name.GetHashCode() : 1234);
            // set pieces: a floating rock village and a trading station above the harbour
            void Add(string id, Vector3 off, float spin, float bob, bool ship = false)
            {
                // "MESHY_X|AI_X": the Meshy model when it has been imported, else the older TRELLIS one
                if (id.Contains("|")) { var two = id.Split('|'); id = ArtLibrary.Model("Props/" + two[0] + "/" + two[0]) != null ? two[0] : two[1]; }
                var go = AiArt.Prop(id, root, false, ship);
                if (go != null && ship && Glows(id)) AiArt.AddEngineGlow(go, new Color(.35f, .7f, 1f) * 4f);
                if (go != null) pieces.Add(new Piece { Go = go, Off = off, Spin = spin, Bob = bob });
            }
            Add("MESHY_IlhaFlutuante|AI_IlhaFlutuante", new Vector3(1500, 200, -900), 0, 6);
            Add("MESHY_Estacao|AI_Estacao", new Vector3(-2200, 700, 2000), .6f, 0);
            Add("MESHY_EstacaoAnel|AI_EstacaoAnel", new Vector3(2600, 1400, 2400), 1.2f, 0);
            Add("MESHY_NaveCapital|AI_NaveCapital", new Vector3(-900, 950, -2600), 0, 12, true);   // a capital ship riding at anchor
            Add("MESHY_CidadeTorres|AI_CidadeTorres", new Vector3(-3200, 250, 700), 0, 4);     // a spired rock city drifting off the harbour
            Add("MESHY_PortoTorres|AI_PortoTorres", new Vector3(2300, 120, -2300), 0, 4);
            // crew and a tavern on the harbour rock (the top platform sits at the port centre)
            Add("MESHY_PortoTaberna|AI_PortoTaberna", new Vector3(95, 0, -40), 0, 0);
            Add("MESHY_Bruto|AI_Bruto", new Vector3(70, 0, 10), 0, 0);
            Add("MESHY_Alien|AI_Alien", new Vector3(72, 0, 13), 0, 0);
            Add("MESHY_Capitao2|AI_Heroi", new Vector3(68, 0, 15), 0, 0);
            Add("MESHY_Heroina|AI_Heroina", new Vector3(66, 0, 11), 0, 0);
            Add("MESHY_Capitao|AI_Capitao", new Vector3(74, 0, 9), 0, 0);
            Add("MESHY_Robo|AI_Robo", new Vector3(70.5f, 0, 13.5f), 0, 0);
            Add("MESHY_Buggy|AI_Buggy", new Vector3(80, 0, 25), 0, 0);
            // Pedro's own Meshy models: a solar galleon riding at anchor off the rock, a sail skyboard by the buggy
            Add("MESHY_Nave", new Vector3(160, 30, 40), 0, 1.5f, true);
            Add("MESHY_GaleaoPorto", new Vector3(150, 22, -60), 0, 1.2f, true);   // the old docked galleon of the harbour frame
            // ships riding at anchor off the harbour (one of each class, so the port reads busy up close)
            Add("MESHY_GaleaoVermelho|AI_GaleaoVermelho", new Vector3(240, 45, 10), 0, 1.5f, true);
            Add("MESHY_NaveCaca|AI_NaveCaca", new Vector3(205, 38, 110), 0, 1f, true);
            Add("MESHY_NaveCaca2", new Vector3(225, 42, 150), 0, 1f, true);
            Add("MESHY_Inimigo|AI_Inimigo", new Vector3(270, 60, -130), 0, 1.5f, true);
            Add("MESHY_NaveHangar|AI_NaveHangar", new Vector3(185, 34, -115), 0, 1f, true);
            Add("MESHY_Prancha", new Vector3(84, .6f, 20), 0, .15f, true);
            // sea of clouds: more spired cities drifting at a distance
            Add("MESHY_CidadeNuvens", new Vector3(-1800, 380, -1600), 0, 8);
            Add("MESHY_CidadeNuvens", new Vector3(3400, 520, 600), 0, 10);
            Add("MESHY_CidadeNuvens", new Vector3(600, 260, 3200), 0, 6);
            Add("MESHY_Cidadela", new Vector3(-1300, 650, 1700), .3f, 10);   // the spired citadel of the night-port frame
            // night port: dockworkers among the cargo on the harbour rock
            Add("MESHY_Estivador", new Vector3(88, 0, -30), 0, 0);
            Add("MESHY_Estivador", new Vector3(91, 0, -26), 0, 0);
            Add("MESHY_Caixotes", new Vector3(86, 0, -34), 0, 0);
            Add("MESHY_Caixotes", new Vector3(93, 0, -31), 0, 0);
            Add("MESHY_Barris", new Vector3(89, 0, -35), 0, 0);
            Add("MESHY_Barris", new Vector3(84, 0, -28), 0, 0);
            Add("MESHY_Skiff", new Vector3(100, 1.2f, -20), 0, .2f, true);   // a skiff tied up at the quay
            Add("MESHY_PranchaJato", new Vector3(82, .5f, 17), 0, .1f, true);
            for (int l = 0; l < 6; l++) Add("MESHY_Lanterna", new Vector3(78 + l * 6, 0, -38 + (l % 2) * 14), 0, 0);   // lamp posts along the quay
            int n = 0;
            for (int k = 0; k < 24; k++)
            {
                var (id, len) = Fleet[k % Fleet.Length];
                var mid = "MESHY_" + id.Substring(3);   // the Meshy remake when it exists
                if (ArtLibrary.Model("Props/" + mid + "/" + mid) != null) id = mid;
                var go = AiArt.Prop(id, root, false, true);
                if (go == null) continue;
                go.name = id + " (trÃ¡fego)";
                if (id != "AI_BaleiaCeu" && Glows(id)) AiArt.AddEngineGlow(go, new Color(.35f, .7f, 1f) * 4f);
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
