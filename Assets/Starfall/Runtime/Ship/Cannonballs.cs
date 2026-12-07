// Server-side cannonballs. Balls fly straight (space has no drag) for a few seconds and hit any ship hull or planet in
// their way. Only the server runs this; clients only see the visual balls that CannonFx spawns from the shot RPC.
using System.Collections.Generic;
using Starfall.Net;
using Starfall.World;
using UnityEngine;

namespace Starfall.Ship
{
    public sealed class Cannonballs : MonoBehaviour
    {
        struct Ball { public ShipNet From; public ulong Shooter; public Vector3 Pos, Vel; public float Life; }

        static Cannonballs instance;
        readonly List<Ball> balls = new();
        const float Lifetime = 5f;

        public static void Fire(ShipNet from, ulong shooter, Vector3 pos, Vector3 vel)
        {
            if (instance == null)
            {
                var go = new GameObject("Balas de canhão"); DontDestroyOnLoad(go); instance = go.AddComponent<Cannonballs>();
                FloatingOrigin.Shifted += d => { if (instance == null) return; for (int i = 0; i < instance.balls.Count; i++) { var b = instance.balls[i]; b.Pos -= d; instance.balls[i] = b; } };
            }
            instance.balls.Add(new Ball { From = from, Shooter = shooter, Pos = pos, Vel = vel, Life = Lifetime });
        }

        void Update()
        {
            float dt = Time.deltaTime;
            var U = Universe.Instance;
            for (int i = balls.Count - 1; i >= 0; i--)
            {
                var b = balls[i];
                b.Life -= dt;
                // sub-steps so fast balls cannot skip through a thin hull
                int steps = Mathf.Clamp(Mathf.CeilToInt(b.Vel.magnitude * dt / 4f), 1, 8);
                float h = dt / steps; bool done = b.Life <= 0;
                for (int k = 0; k < steps && !done; k++)
                {
                    b.Pos += b.Vel * h;
                    foreach (var s in ShipNet.All)
                    {
                        if (s == b.From || s.Model == null || !s.IsSpawned) continue;
                        if ((s.transform.position - b.Pos).sqrMagnitude > (s.Model.Radius + 5) * (s.Model.Radius + 5)) continue;
                        if (!ShipBuilder.InsideHull(s.Model, s.transform.InverseTransformPoint(b.Pos), .4f)) continue;
                        s.ApplyHitServer(b.From, b.Shooter, b.Pos, ShipNet.BallDamage * GunnerBonus(b.Shooter) * Starfall.Gameplay.Shipyard.ShipyardServer.DamageMul(b.From));
                        done = true; break;
                    }
                    if (!done && U != null && U.Ready)
                    {
                        var body = U.Nearest(b.Pos, out float surf);
                        if (body != null && surf < 0 && b.From != null) { b.From.ImpactFx(b.Pos, false); done = true; }
                    }
                }
                if (done) balls.RemoveAt(i); else balls[i] = b;
            }
        }

        // captain's Pontaria talent (server only; 1 when the gameplay layer is not running)
        static float GunnerBonus(ulong shooter)
        {
            try { return Starfall.Gameplay.Progression.CaptainServer.Instance ? Starfall.Gameplay.Progression.CaptainRules.DamageMultiplier(Starfall.Gameplay.Progression.CaptainServer.For(shooter)) : 1f; }
            catch { return 1f; }
        }
    }
}
